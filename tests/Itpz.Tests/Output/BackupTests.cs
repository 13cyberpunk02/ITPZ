using System.Formats.Tar;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Itpz.Tests.Infrastructure;
using Itpz.Tests.Workspaces;

namespace Itpz.Tests.Output;

public sealed class BackupTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Root = "/ExplanatoryNote[1]";
    private const string Documents = Root + "/ProjectDecisionDocuments[1]";
    private const string Document = Documents + "/Document[1]";
    private const int PartSize = 8 * 1024 * 1024;

    private CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<JsonElement> NodeAsync(HttpClient client, string id, string path) =>
        await (await client.GetAsync($"/api/workspaces/{id}/content?path={Uri.EscapeDataString(path)}", Ct)).JsonAsync();

    private async Task SaveAsync(HttpClient client, string id, string path, object[] items) =>
        (await client.PutAsJsonAsync($"/api/workspaces/{id}/content?path={Uri.EscapeDataString(path)}",
            new { fingerprint = (await NodeAsync(client, id, path)).GetProperty("fingerprint").GetString(), items }, Http.Json, Ct)).EnsureSuccessStatusCode();

    private static ByteArrayContent Bytes(ReadOnlyMemory<byte> data) =>
        new(data.ToArray()) { Headers = { ContentType = new MediaTypeHeaderValue("application/octet-stream") } };

    private async Task<string> UploadAsync(HttpClient client, string id, string name, string folder, byte[] data)
    {
        var started = await (await client.PostAsJsonAsync($"/api/workspaces/{id}/files", new { name, folder, size = data.Length }, Http.Json, Ct)).JsonAsync();
        var fileId = started.GetProperty("file").GetProperty("id").GetString()!;

        for (var (offset, number) = (0, 1); offset < data.Length; offset += PartSize, number++)
        {
            (await client.PutAsync($"/api/workspaces/{id}/files/{fileId}/parts/{number}", Bytes(data.AsMemory(offset, Math.Min(PartSize, data.Length - offset))), Ct)).EnsureSuccessStatusCode();
        }

        (await client.PostAsync($"/api/workspaces/{id}/files/{fileId}/complete", null, Ct)).EnsureSuccessStatusCode();

        return fileId;
    }

    /// <summary>Восстановление так, как это делает браузер: начать, загрузить части, завершить.</summary>
    private async Task<HttpResponseMessage> RestoreAsync(HttpClient client, byte[] archive, int? skipPart = null)
    {
        var started = await (await client.PostAsync("/api/restores", null, Ct)).JsonAsync();
        var restoreId = started.GetProperty("id").GetString();
        var partSize = started.GetProperty("partSize").GetInt32();
        var parts = 0;

        for (var offset = 0; offset < archive.Length; offset += partSize)
        {
            parts++;

            if (parts != skipPart)
            {
                (await client.PutAsync($"/api/restores/{restoreId}/parts/{parts}", Bytes(archive.AsMemory(offset, Math.Min(partSize, archive.Length - offset))), Ct)).EnsureSuccessStatusCode();
            }
        }

        return await client.PostAsJsonAsync($"/api/restores/{restoreId}/complete", new { parts }, Http.Json, Ct);
    }

    private static async Task<string> ArchiveErrorAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        return (await response.JsonAsync()).GetProperty("errors").GetProperty("archive")[0].GetString()!;
    }

    private async Task<(string Id, byte[] Large)> ProjectWithFilesAsync(HttpClient client)
    {
        var id = (await client.CreateWorkspaceAsync("Резервируемый")).GetProperty("id").GetString()!;
        await SaveAsync(client, id, Root, [new { name = "ExplanatoryNoteNumber", value = "ПЗ-КОПИЯ" }, new { name = "ProjectDecisionDocuments" }]);
        await SaveAsync(client, id, Documents, [new { name = "Document" }]);
        await SaveAsync(client, id, Document, [new { name = "DocName", value = "Задание" }, new { name = "File" }]);

        // Больше одной части - копия раскладывает его в хранилище частями.
        var large = new byte[PartSize + 12345];
        new Random(7).NextBytes(large);
        var fileId = await UploadAsync(client, id, "Задание.pdf", "ИРД/Исходные", large);
        await UploadAsync(client, id, "черновик.txt", "", Encoding.UTF8.GetBytes("черновик"));
        foreach (var signature in new[] { "Задание.pdf.sig", "Задание.pdf.1.sig" })
        {
            (await client.PostAsync($"/api/workspaces/{id}/files/{fileId}/signatures",
                new MultipartFormDataContent { { new ByteArrayContent(Encoding.UTF8.GetBytes(signature)), "signature", signature } }, Ct)).EnsureSuccessStatusCode();
        }

        var fileSection = Document + "/File[1]";
        (await client.PutAsJsonAsync($"/api/workspaces/{id}/content/file?path={Uri.EscapeDataString(fileSection)}",
            new { fingerprint = (await NodeAsync(client, id, fileSection)).GetProperty("fingerprint").GetString(), fileId }, Http.Json, Ct)).EnsureSuccessStatusCode();

        return (id, large);
    }

    private static string FilesSummary(JsonElement files) => string.Join("; ", files.EnumerateArray()
        .OrderBy(file => file.GetProperty("folder").GetString()).ThenBy(file => file.GetProperty("name").GetString())
        .Select(file => $"{file.GetProperty("folder").GetString()}/{file.GetProperty("name").GetString()} {file.GetProperty("size").GetInt64()} {file.GetProperty("checksum").GetString()} {file.GetProperty("status").GetString()} [" +
            string.Join(", ", file.GetProperty("signatures").EnumerateArray().Select(signature => $"{signature.GetProperty("name").GetString()} {signature.GetProperty("checksum").GetString()}")) + "]"));

    [Fact]
    public async Task Backup_restores_as_a_new_project_with_note_files_folders_and_signatures()
    {
        var owner = await factory.UserAsync("bak-owner");
        var (id, large) = await ProjectWithFilesAsync(owner);

        var response = await owner.GetAsync($"/api/workspaces/{id}/backup", Ct);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal("application/x-tar", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("ИТ-01.itpz", response.Content.Headers.ContentDisposition?.FileNameStar);
        var archive = await response.Content.ReadAsByteArrayAsync(Ct);
        // Внутри - обычный TAR: опись первой, затем записка и файлы по папкам.
        var names = new List<string>();
        await using (var reader = new TarReader(new MemoryStream(archive)))
        {
            while (await reader.GetNextEntryAsync(cancellationToken: Ct) is { } entry)
            {
                names.Add(entry.Name);
            }
        }

        Assert.Equal(["manifest.json", "note.xml", "files/черновик.txt", "files/ИРД/Исходные/Задание.pdf", "signatures/ИРД/Исходные/Задание.pdf/Задание.pdf.1.sig", "signatures/ИРД/Исходные/Задание.pdf/Задание.pdf.sig"], names);

        // Восстанавливает другой человек - как на другом сервере: проект новый, владелец - он.
        var other = await factory.UserAsync("bak-other");
        var restored = await RestoreAsync(other, archive);
        Assert.True(restored.IsSuccessStatusCode, await restored.Content.ReadAsStringAsync(Ct));
        var workspace = await restored.JsonAsync();
        var newId = workspace.GetProperty("id").GetString()!;
        Assert.NotEqual(id, newId);
        Assert.Equal("Резервируемый", workspace.GetProperty("name").GetString());

        Assert.Equal(await owner.GetStringAsync($"/api/workspaces/{id}/content/xml", Ct), await other.GetStringAsync($"/api/workspaces/{newId}/content/xml", Ct));

        var before = await (await owner.GetAsync($"/api/workspaces/{id}/files", Ct)).JsonAsync();
        var after = await (await other.GetAsync($"/api/workspaces/{newId}/files", Ct)).JsonAsync();
        Assert.Equal(FilesSummary(before), FilesSummary(after));
        Assert.Contains("ИРД/Исходные/Задание.pdf", FilesSummary(after));
        Assert.Contains("Linked", FilesSummary(after));

        var largeId = after.EnumerateArray().First(file => file.GetProperty("name").GetString() == "Задание.pdf").GetProperty("id").GetString();
        Assert.Equal(large, await other.GetByteArrayAsync($"/api/workspaces/{newId}/files/{largeId}/content", Ct));
    }

    [Fact]
    public async Task Damaged_incomplete_or_foreign_archive_is_rejected_with_a_clear_message()
    {
        var client = await factory.UserAsync("bak-bad");
        var (id, _) = await ProjectWithFilesAsync(client);
        var archive = await client.GetByteArrayAsync($"/api/workspaces/{id}/backup", Ct);

        // Байт в середине большого файла: размер тот же, контрольная сумма - нет.
        var damaged = archive.ToArray();
        damaged[damaged.Length / 2] ^= 0xFF;
        Assert.Contains("повреждён", await ArchiveErrorAsync(await RestoreAsync(client, damaged)));

        Assert.Contains("не полностью", await ArchiveErrorAsync(await RestoreAsync(client, archive, skipPart: 2)));
        Assert.Contains("резервная копия", await ArchiveErrorAsync(await RestoreAsync(client, Encoding.UTF8.GetBytes("<ExplanatoryNote/>"))));

        // Ничего не создано: у пользователя по-прежнему один проект.
        var projects = await (await client.GetAsync("/api/workspaces", Ct)).JsonAsync();
        Assert.Single(projects.GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task Stranger_cannot_download_a_closed_project_backup()
    {
        var owner = await factory.UserAsync("bak-closed");
        var id = (await owner.CreateWorkspaceAsync("Закрытый")).GetProperty("id").GetString();
        var stranger = await factory.UserAsync("bak-stranger");

        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/workspaces/{id}/backup", Ct)).StatusCode);
    }
}

