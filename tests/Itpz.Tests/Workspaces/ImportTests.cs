using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Itpz.Tests.Infrastructure;

namespace Itpz.Tests.Workspaces;

public sealed class ImportTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private CancellationToken Ct => TestContext.Current.CancellationToken;

    static ImportTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private async Task<HttpResponseMessage> ImportAsync(HttpClient client, byte[] xml, string fileName = "записка.xml", string name = "Из XML")
    {
        var file = new ByteArrayContent(xml) { Headers = { ContentType = new MediaTypeHeaderValue("application/xml") } };
        var form = new MultipartFormDataContent
        {
            { file, "note", fileName },
            { new StringContent(name), "name" },
            { new StringContent("ИМП-1"), "code" },
            { new StringContent("LinearObject"), "type" },
        };

        return await client.PostAsync("/api/workspaces/import", form, Ct);
    }

    private static async Task<string> FieldErrorAsync(HttpResponseMessage response, string field)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.JsonAsync();

        return problem.GetProperty("errors").GetProperty(field)[0].GetString()!;
    }

    [Fact]
    public async Task Imported_note_becomes_a_checked_project_of_its_format()
    {
        var client = await factory.UserAsync("imp-ok");
        var xml = """<?xml version="1.0" encoding="windows-1251"?><ExplanatoryNote SchemaVersion="01.07"><ExplanatoryNoteNumber>ПЗ-Импорт</ExplanatoryNoteNumber><ExplanatoryNoteYear>2026</ExplanatoryNoteYear></ExplanatoryNote>""";

        var response = await ImportAsync(client, Encoding.GetEncoding(1251).GetBytes(xml));

        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        var workspace = await response.JsonAsync();
        var id = workspace.GetProperty("id").GetString();
        Assert.Equal("Из XML", workspace.GetProperty("name").GetString());
        Assert.Equal("01.07", workspace.GetProperty("format").GetProperty("version").GetString());
        Assert.True(workspace.GetProperty("errorCount").GetInt32() > 0);

        var note = await client.GetStringAsync($"/api/workspaces/{id}/content/xml", Ct);
        Assert.Contains("ПЗ-Импорт", note);
        Assert.StartsWith("<?xml version=\"1.0\" encoding=\"utf-8\"?>", note);
    }

    [Theory]
    [InlineData("""<ExplanatoryNote SchemaVersion="09.99" />""", "Формат записки 09.99 не загружен")]
    [InlineData("""<ExplanatoryNote />""", "не указана версия формата")]
    [InlineData("""<Invoice SchemaVersion="01.07" />""", "Это не пояснительная записка")]
    [InlineData("""<ExplanatoryNote SchemaVersion="01.07">""", "не читается как XML")]
    [InlineData("""<!DOCTYPE x [<!ENTITY e SYSTEM "file:///etc/passwd">]><ExplanatoryNote SchemaVersion="01.07">&e;</ExplanatoryNote>""", "не читается как XML")]
    public async Task Unusable_files_are_rejected_with_a_clear_reason(string xml, string reason)
    {
        var client = await factory.UserAsync("imp-bad");

        Assert.Contains(reason, await FieldErrorAsync(await ImportAsync(client, Encoding.UTF8.GetBytes(xml)), "note"));
    }

    [Fact]
    public async Task Form_fields_are_validated_like_a_new_project()
    {
        var client = await factory.UserAsync("imp-form");

        Assert.Equal("Нужен файл .xml", await FieldErrorAsync(await ImportAsync(client, [1, 2], "записка.pdf"), "note"));
        Assert.NotNull(await FieldErrorAsync(await ImportAsync(client, Encoding.UTF8.GetBytes("<a/>"), name: " "), "name"));
    }
}
