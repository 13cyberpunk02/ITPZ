using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Itpz.Application.Common.Files;
using Itpz.Tests.Infrastructure;
using Itpz.Tests.Workspaces;

namespace Itpz.Tests.Files;

public sealed class FileTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private CancellationToken Ct => TestContext.Current.CancellationToken;

    private static byte[] RandomBytes(int size)
    {
        var data = new byte[size];
        Random.Shared.NextBytes(data);

        return data;
    }

    private async Task<HttpResponseMessage> StartAsync(HttpClient client, string id, string name, long size, string? folder = null) =>
        await client.PostAsJsonAsync($"/api/workspaces/{id}/files", new { name, folder, size }, Http.Json, Ct);

    private async Task<HttpResponseMessage> PartAsync(HttpClient client, string id, string fileId, int number, ReadOnlyMemory<byte> data)
    {
        var content = new ReadOnlyMemoryContent(data);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");

        return await client.PutAsync($"/api/workspaces/{id}/files/{fileId}/parts/{number}", content, Ct);
    }

    /// <summary>Полная загрузка: начало, все части, завершение.</summary>
    private async Task<JsonElement> UploadAsync(HttpClient client, string id, string name, byte[] data, string? folder = null)
    {
        var started = await (await StartAsync(client, id, name, data.Length, folder)).JsonAsync();
        var fileId = started.GetProperty("file").GetProperty("id").GetString()!;
        var partSize = started.GetProperty("partSize").GetInt32();

        for (var (number, offset) = (1, 0); offset < data.Length; number++, offset += partSize)
        {
            var response = await PartAsync(client, id, fileId, number, data.AsMemory(offset, Math.Min(partSize, data.Length - offset)));
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        }

        var completed = await client.PostAsync($"/api/workspaces/{id}/files/{fileId}/complete", null, Ct);
        Assert.True(completed.IsSuccessStatusCode, await completed.Content.ReadAsStringAsync(Ct));

        return await completed.JsonAsync();
    }

    [Fact]
    public async Task Large_file_is_uploaded_in_parts_with_crc32_and_downloaded_intact()
    {
        var client = await factory.UserAsync("files-big");
        var id = (await client.CreateWorkspaceAsync()).GetProperty("id").GetString()!;
        var data = RandomBytes((2 * FileLimits.PartSize) + 12_345);

        var file = await UploadAsync(client, id, "Модель.ifc", data, folder: "ИИ/Модели");

        Assert.Equal(Crc32.Format(Crc32.Append(0, data)), file.GetProperty("checksum").GetString());
        Assert.Equal("Unlinked", file.GetProperty("status").GetString());
        Assert.Equal("ifc", file.GetProperty("extension").GetString());
        Assert.Equal("ИИ/Модели", file.GetProperty("folder").GetString());

        var downloaded = await client.GetByteArrayAsync($"/api/workspaces/{id}/files/{file.GetProperty("id").GetString()}/content", Ct);
        Assert.Equal(data, downloaded);

        var list = await (await client.GetAsync($"/api/workspaces/{id}/files", Ct)).JsonAsync();
        Assert.Equal(data.Length, Assert.Single(list.EnumerateArray()).GetProperty("size").GetInt64());
    }

    [Fact]
    public async Task Interrupted_upload_resumes_and_wrong_parts_are_explained()
    {
        var client = await factory.UserAsync("files-resume");
        var id = (await client.CreateWorkspaceAsync()).GetProperty("id").GetString()!;
        var data = RandomBytes(FileLimits.PartSize + 10);
        var started = await (await StartAsync(client, id, "отчёт.pdf", data.Length)).JsonAsync();
        var fileId = started.GetProperty("file").GetProperty("id").GetString()!;
        Assert.Equal(2, started.GetProperty("totalParts").GetInt32());

        Assert.Equal(HttpStatusCode.OK, (await PartAsync(client, id, fileId, 1, data.AsMemory(0, FileLimits.PartSize))).StatusCode);

        var skipped = await PartAsync(client, id, fileId, 3, data.AsMemory(0, 10));
        var wrongSize = await PartAsync(client, id, fileId, 2, data.AsMemory(0, 5));
        var early = await client.PostAsync($"/api/workspaces/{id}/files/{fileId}/complete", null, Ct);
        var repeated = await (await PartAsync(client, id, fileId, 1, data.AsMemory(0, FileLimits.PartSize))).JsonAsync();

        Assert.Equal("У файла всего 2 части", (await skipped.JsonAsync()).GetProperty("errors").GetProperty("partNumber")[0].GetString());
        Assert.Equal("Часть 2 должна быть размером 10 байт, получено 5", (await wrongSize.JsonAsync()).GetProperty("errors").GetProperty("content")[0].GetString());
        Assert.StartsWith("Загружено частей: 1 из 2", (await early.JsonAsync()).GetProperty("errors").GetProperty("parts")[0].GetString());
        Assert.Equal(2, repeated.GetProperty("nextPart").GetInt32());
        Assert.Equal(FileLimits.PartSize, repeated.GetProperty("file").GetProperty("received").GetInt64());

        Assert.Equal(HttpStatusCode.OK, (await PartAsync(client, id, fileId, 2, data.AsMemory(FileLimits.PartSize))).StatusCode);
        var file = await (await client.PostAsync($"/api/workspaces/{id}/files/{fileId}/complete", null, Ct)).JsonAsync();
        Assert.Equal(Crc32.Format(Crc32.Append(0, data)), file.GetProperty("checksum").GetString());
    }

    [Fact]
    public async Task Names_are_checked_and_unique_within_folder()
    {
        var client = await factory.UserAsync("files-names");
        var id = (await client.CreateWorkspaceAsync()).GetProperty("id").GetString()!;
        await UploadAsync(client, id, "план.pdf", RandomBytes(100));

        var duplicate = await StartAsync(client, id, "план.pdf", 10);
        var otherFolder = await StartAsync(client, id, "план.pdf", 10, folder: "Архив");
        var badName = await StartAsync(client, id, "a/b.pdf", 10);
        var badFolder = await StartAsync(client, id, "c.pdf", 10, folder: "../etc");
        var empty = await StartAsync(client, id, "d.pdf", 0);

        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal("В проекте уже есть файл «план.pdf»", (await duplicate.JsonAsync()).GetProperty("detail").GetString());
        Assert.Equal(HttpStatusCode.OK, otherFolder.StatusCode);
        Assert.True((await badName.JsonAsync()).GetProperty("errors").TryGetProperty("name", out _));
        Assert.True((await badFolder.JsonAsync()).GetProperty("errors").TryGetProperty("folder", out _));
        Assert.True((await empty.JsonAsync()).GetProperty("errors").TryGetProperty("size", out _));
    }

    [Fact]
    public async Task Signatures_are_added_downloaded_and_removed()
    {
        var client = await factory.UserAsync("files-sig");
        var id = (await client.CreateWorkspaceAsync()).GetProperty("id").GetString()!;
        var fileId = (await UploadAsync(client, id, "раздел1.pdf", RandomBytes(500))).GetProperty("id").GetString()!;
        var signatureBytes = Encoding.ASCII.GetBytes("-----BEGIN PKCS7-----");

        async Task<HttpResponseMessage> AddAsync()
        {
            var form = new MultipartFormDataContent { { new ByteArrayContent(signatureBytes), "signature", "раздел1.pdf.sig" } };

            return await client.PostAsync($"/api/workspaces/{id}/files/{fileId}/signatures", form, Ct);
        }

        var file = await (await AddAsync()).JsonAsync();
        var signature = Assert.Single(file.GetProperty("signatures").EnumerateArray());
        Assert.Equal(Crc32.Format(Crc32.Append(0, signatureBytes)), signature.GetProperty("checksum").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await AddAsync()).StatusCode);

        var signatureId = signature.GetProperty("id").GetString();
        Assert.Equal(signatureBytes, await client.GetByteArrayAsync($"/api/workspaces/{id}/files/{fileId}/signatures/{signatureId}", Ct));

        var afterDelete = await (await client.DeleteAsync($"/api/workspaces/{id}/files/{fileId}/signatures/{signatureId}", Ct)).JsonAsync();
        Assert.Empty(afterDelete.GetProperty("signatures").EnumerateArray());
    }

    [Fact]
    public async Task Files_are_deleted_and_readers_cannot_change_them()
    {
        var owner = await factory.UserAsync("files-owner");
        var reader = await factory.UserAsync("files-reader");
        var id = (await owner.CreateWorkspaceAsync(isPublic: true)).GetProperty("id").GetString()!;
        var fileId = (await UploadAsync(owner, id, "a.txt", RandomBytes(10))).GetProperty("id").GetString()!;

        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync($"/api/workspaces/{id}/files/{fileId}/content", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await StartAsync(reader, id, "b.txt", 10)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.DeleteAsync($"/api/workspaces/{id}/files/{fileId}", Ct)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/workspaces/{id}/files/{fileId}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync($"/api/workspaces/{id}/files/{fileId}/content", Ct)).StatusCode);
    }
}
