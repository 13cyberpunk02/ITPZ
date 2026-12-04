using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Itpz.Application.Common.Files;
using Itpz.Tests.Infrastructure;
using Itpz.Tests.Workspaces;

namespace Itpz.Tests.Files;

public sealed class AttachFileTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Root = "/ExplanatoryNote[1]";
    private const string Documents = Root + "/ProjectDecisionDocuments[1]";
    private const string Document = Documents + "/Document[1]";
    private const string FileSection = Document + "/File[1]";

    private CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<JsonElement> NodeAsync(HttpClient client, string id, string path) =>
        await (await client.GetAsync($"/api/workspaces/{id}/content?path={Uri.EscapeDataString(path)}", Ct)).JsonAsync();

    private async Task<HttpResponseMessage> SaveAsync(HttpClient client, string id, string path, object[] items) =>
        await client.PutAsJsonAsync($"/api/workspaces/{id}/content?path={Uri.EscapeDataString(path)}",
            new { fingerprint = (await NodeAsync(client, id, path)).GetProperty("fingerprint").GetString(), items }, Http.Json, Ct);

    private async Task<HttpResponseMessage> AttachAsync(HttpClient client, string id, string path, string fileId) =>
        await client.PutAsJsonAsync($"/api/workspaces/{id}/content/file?path={Uri.EscapeDataString(path)}",
            new { fingerprint = (await NodeAsync(client, id, path)).GetProperty("fingerprint").GetString(), fileId }, Http.Json, Ct);

    private async Task<JsonElement> UploadAsync(HttpClient client, string id, string name, byte[] data, string folder)
    {
        var started = await (await client.PostAsJsonAsync($"/api/workspaces/{id}/files", new { name, folder, size = data.Length }, Http.Json, Ct)).JsonAsync();
        var fileId = started.GetProperty("file").GetProperty("id").GetString()!;
        var content = new ByteArrayContent(data) { Headers = { ContentType = new MediaTypeHeaderValue("application/octet-stream") } };
        (await client.PutAsync($"/api/workspaces/{id}/files/{fileId}/parts/1", content, Ct)).EnsureSuccessStatusCode();

        return await (await client.PostAsync($"/api/workspaces/{id}/files/{fileId}/complete", null, Ct)).JsonAsync();
    }

    /// <summary>Проект с одним документом, в котором выбран вариант «Файл», и загруженный файл с подписью.</summary>
    private async Task<(HttpClient Client, string Id, string FileId, byte[] Data)> PrepareAsync(string login)
    {
        var client = await factory.UserAsync(login);
        var id = (await client.CreateWorkspaceAsync()).GetProperty("id").GetString()!;
        (await SaveAsync(client, id, Root, [new { name = "ProjectDecisionDocuments" }])).EnsureSuccessStatusCode();
        (await SaveAsync(client, id, Documents, [new { name = "Document" }])).EnsureSuccessStatusCode();
        (await SaveAsync(client, id, Document, [new { name = "DocName", value = "Задание на проектирование" }, new { name = "File" }])).EnsureSuccessStatusCode();

        var data = Encoding.UTF8.GetBytes("%PDF-1.7 задание");
        var fileId = (await UploadAsync(client, id, "Задание.pdf", data, "ИРД")).GetProperty("id").GetString()!;
        var form = new MultipartFormDataContent { { new ByteArrayContent([1, 2, 3]), "signature", "Задание.pdf.sig" } };
        (await client.PostAsync($"/api/workspaces/{id}/files/{fileId}/signatures", form, Ct)).EnsureSuccessStatusCode();

        return (client, id, fileId, data);
    }

    private static Dictionary<string, string?> Values(JsonElement node) => node.GetProperty("items").EnumerateArray()
        .Where(item => !item.GetProperty("isSection").GetBoolean())
        .ToDictionary(item => item.GetProperty("name").GetString()!, item => item.GetProperty("value").GetString());

    private async Task<string> StatusAsync(HttpClient client, string id, string fileId) =>
        (await (await client.GetAsync($"/api/workspaces/{id}/files", Ct)).JsonAsync()).EnumerateArray()
            .Single(file => file.GetProperty("id").GetString() == fileId).GetProperty("status").GetString()!;

    [Fact]
    public async Task Attached_file_fills_section_and_becomes_linked()
    {
        var (client, id, fileId, data) = await PrepareAsync("attach-fill");

        var response = await AttachAsync(client, id, FileSection, fileId);

        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        var section = await response.JsonAsync();
        var values = Values(section);
        Assert.Equal("Задание.pdf", values["FileName"]);
        Assert.Equal("pdf", values["FileFormat"]);
        Assert.Equal("ИРД", values["FileRelativePath"]);
        Assert.Equal(Crc32.Format(Crc32.Append(0, data)), values["FileChecksum"]);
        Assert.Equal(["FileName", "FileFormat", "FileRelativePath", "FileChecksum", "SignFile"], section.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("name").GetString()));
        Assert.Empty(section.GetProperty("problems").EnumerateArray());

        var sign = Values(await NodeAsync(client, id, FileSection + "/SignFile[1]"));
        Assert.Equal("Задание.pdf.sig", sign["FileName"]);
        Assert.Equal("sig", sign["FileFormat"]);
        Assert.Equal(Crc32.Format(Crc32.Append(0, [1, 2, 3])), sign["FileChecksum"]);

        Assert.Equal("Linked", await StatusAsync(client, id, fileId));
        var delete = await client.DeleteAsync($"/api/workspaces/{id}/files/{fileId}", Ct);
        Assert.Equal(HttpStatusCode.Conflict, delete.StatusCode);
        Assert.StartsWith("Файл используется в записке", (await delete.JsonAsync()).GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Removing_section_unlinks_file()
    {
        var (client, id, fileId, _) = await PrepareAsync("attach-unlink");
        (await AttachAsync(client, id, FileSection, fileId)).EnsureSuccessStatusCode();

        (await SaveAsync(client, id, Document, [new { name = "DocName", value = "Задание на проектирование" }, new { name = "Link", value = "https://example.org" }])).EnsureSuccessStatusCode();

        Assert.Equal("Unlinked", await StatusAsync(client, id, fileId));
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/workspaces/{id}/files/{fileId}", Ct)).StatusCode);
    }

    [Fact]
    public async Task Changed_checksum_and_missing_file_are_reported_by_check()
    {
        var (client, id, fileId, _) = await PrepareAsync("attach-mismatch");
        (await AttachAsync(client, id, FileSection, fileId)).EnsureSuccessStatusCode();

        var edited = await (await SaveAsync(client, id, FileSection,
        [
            new { name = "FileName", value = "Задание.pdf" },
            new { name = "FileFormat", value = "pdf" },
            new { name = "FileRelativePath", value = "ИРД" },
            new { name = "FileChecksum", value = "00000000" },
        ])).JsonAsync();
        Assert.Contains(edited.GetProperty("problems").EnumerateArray(), problem => problem.GetProperty("message").GetString()!.StartsWith("Контрольная сумма 00000000 не совпадает", StringComparison.Ordinal));

        var missing = await (await SaveAsync(client, id, FileSection,
        [
            new { name = "FileName", value = "Нет такого.pdf" },
            new { name = "FileFormat", value = "pdf" },
            new { name = "FileChecksum", value = "00000000" },
        ])).JsonAsync();
        Assert.Contains(missing.GetProperty("problems").EnumerateArray(), problem => problem.GetProperty("message").GetString() == "Файл «Нет такого.pdf» не загружен в проект");
        Assert.Equal("Unlinked", await StatusAsync(client, id, fileId));
    }

    [Fact]
    public async Task Only_file_sections_accept_files_and_stale_fingerprint_conflicts()
    {
        var (client, id, fileId, _) = await PrepareAsync("attach-wrong");

        var wrongSection = await AttachAsync(client, id, Document, fileId);
        Assert.Equal("К этому разделу нельзя привязать файл", (await wrongSection.JsonAsync()).GetProperty("errors").GetProperty("path")[0].GetString());

        var stale = await client.PutAsJsonAsync($"/api/workspaces/{id}/content/file?path={Uri.EscapeDataString(FileSection)}", new { fingerprint = "000000000000000000000000", fileId }, Http.Json, Ct);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        var unknown = await AttachAsync(client, id, FileSection, Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
    }
}
