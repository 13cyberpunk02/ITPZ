using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Itpz.Tests.Infrastructure;
using Itpz.Tests.Workspaces;

namespace Itpz.Tests.Output;

public sealed class OutputTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Root = "/ExplanatoryNote[1]";
    private const string Documents = Root + "/ProjectDecisionDocuments[1]";
    private const string Document = Documents + "/Document[1]";

    private CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<JsonElement> NodeAsync(HttpClient client, string id, string path) =>
        await (await client.GetAsync($"/api/workspaces/{id}/content?path={Uri.EscapeDataString(path)}", Ct)).JsonAsync();

    private async Task SaveAsync(HttpClient client, string id, string path, object[] items) =>
        (await client.PutAsJsonAsync($"/api/workspaces/{id}/content?path={Uri.EscapeDataString(path)}",
            new { fingerprint = (await NodeAsync(client, id, path)).GetProperty("fingerprint").GetString(), items }, Http.Json, Ct)).EnsureSuccessStatusCode();

    private async Task<string> UploadAsync(HttpClient client, string id, string name, string folder, byte[] data)
    {
        var started = await (await client.PostAsJsonAsync($"/api/workspaces/{id}/files", new { name, folder, size = data.Length }, Http.Json, Ct)).JsonAsync();
        var fileId = started.GetProperty("file").GetProperty("id").GetString()!;
        (await client.PutAsync($"/api/workspaces/{id}/files/{fileId}/parts/1", new ByteArrayContent(data) { Headers = { ContentType = new MediaTypeHeaderValue("application/octet-stream") } }, Ct)).EnsureSuccessStatusCode();
        (await client.PostAsync($"/api/workspaces/{id}/files/{fileId}/complete", null, Ct)).EnsureSuccessStatusCode();

        return fileId;
    }

    [Fact]
    public async Task Package_contains_note_linked_files_and_signatures_in_their_folders()
    {
        var client = await factory.UserAsync("out-package");
        var id = (await client.CreateWorkspaceAsync()).GetProperty("id").GetString()!;
        await SaveAsync(client, id, Root, [new { name = "ExplanatoryNoteNumber", value = "ПЗ-77" }, new { name = "ProjectDecisionDocuments" }]);
        await SaveAsync(client, id, Documents, [new { name = "Document" }]);
        await SaveAsync(client, id, Document, [new { name = "DocName", value = "Задание" }, new { name = "File" }]);

        var pdf = Encoding.UTF8.GetBytes("%PDF задание");
        var fileId = await UploadAsync(client, id, "Задание.pdf", "ИРД", pdf);
        await UploadAsync(client, id, "черновик.txt", "", [1, 2, 3]);
        (await client.PostAsync($"/api/workspaces/{id}/files/{fileId}/signatures",
            new MultipartFormDataContent { { new ByteArrayContent([9, 9]), "signature", "Задание.pdf.sig" } }, Ct)).EnsureSuccessStatusCode();
        var fileSection = Document + "/File[1]";
        (await client.PutAsJsonAsync($"/api/workspaces/{id}/content/file?path={Uri.EscapeDataString(fileSection)}",
            new { fingerprint = (await NodeAsync(client, id, fileSection)).GetProperty("fingerprint").GetString(), fileId }, Http.Json, Ct)).EnsureSuccessStatusCode();

        var response = await client.GetAsync($"/api/workspaces/{id}/package", Ct);
        Assert.Equal("application/zip", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("ИТ-01.zip", response.Content.Headers.ContentDisposition?.FileNameStar);

        using var zip = new ZipArchive(new MemoryStream(await response.Content.ReadAsByteArrayAsync(Ct)));
        Assert.Equal(["ИТ-01.xml", "ИРД/Задание.pdf", "ИРД/Задание.pdf.sig"], zip.Entries.Select(entry => entry.FullName));
        Assert.Equal(pdf, Read(zip.GetEntry("ИРД/Задание.pdf")!));
        var noteXml = Encoding.UTF8.GetString(Read(zip.GetEntry("ИТ-01.xml")!));
        Assert.StartsWith("<ExplanatoryNote xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\" xsi:noNamespaceSchemaLocation=\"explanatorynote-01-07.xsd\" SchemaVersion=\"01.07\">", noteXml);
        Assert.Contains("ПЗ-77", noteXml);

        using var full = new ZipArchive(new MemoryStream(await client.GetByteArrayAsync($"/api/workspaces/{id}/package?all=true", Ct)));
        Assert.Contains(full.Entries, entry => entry.FullName == "черновик.txt");
    }

    [Fact]
    public async Task Preview_renders_note_with_format_template_in_isolated_page()
    {
        var owner = await factory.UserAsync("out-preview");
        var stranger = await factory.UserAsync("out-stranger");
        var id = (await owner.CreateWorkspaceAsync()).GetProperty("id").GetString()!;
        await SaveAsync(owner, id, Root, [new { name = "ExplanatoryNoteNumber", value = "ПЗ-12345" }, new { name = "ExplanatoryNoteYear", value = "2026" }]);

        var response = await owner.GetAsync($"/api/workspaces/{id}/preview", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        var policy = string.Join(' ', response.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("default-src 'none'", policy);
        Assert.Contains("sandbox", policy);
        var html = await response.Content.ReadAsStringAsync(Ct);
        // Как на портале Главгосэкспертизы: стандартный режим браузера и базовые стили портала до стилей шаблона.
        Assert.StartsWith("<!DOCTYPE html>", html);
        Assert.True(html.IndexOf("p{line-height:24px}", StringComparison.Ordinal) is > 0 and var portal && portal < html.IndexOf("<style type=", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("<html", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ПЗ-12345", html);

        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/workspaces/{id}/preview", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/workspaces/{id}/package", Ct)).StatusCode);
    }

    private static byte[] Read(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);

        return buffer.ToArray();
    }
}
