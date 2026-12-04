using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Itpz.Tests.Infrastructure;

namespace Itpz.Tests.Schemas;

public sealed class SchemaApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private CancellationToken Ct => TestContext.Current.CancellationToken;

    private const string TestXsl = """
        <xsl:stylesheet version="1.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
          <xsl:template match="/"><html><body><xsl:value-of select="ExplanatoryNote/Title"/></body></html></xsl:template>
        </xsl:stylesheet>
        """;

    private static string TestXsd(string version) => $"""
        <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" elementFormDefault="qualified">
          <xs:element name="ExplanatoryNote">
            <xs:annotation><xs:documentation xml:lang="ru">Тестовая записка</xs:documentation></xs:annotation>
            <xs:complexType>
              <xs:sequence>
                <xs:element name="Title" type="xs:string"><xs:annotation><xs:documentation>Заголовок</xs:documentation></xs:annotation></xs:element>
              </xs:sequence>
              <xs:attribute name="SchemaVersion" type="xs:string" use="required" fixed="{version}"/>
            </xs:complexType>
          </xs:element>
        </xs:schema>
        """;

    private static MultipartFormDataContent Upload(string xsd, string xsl, string xsdName = "schema.xsd", string xslName = "view.xsl")
    {
        var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes(xsd)) { Headers = { ContentType = new MediaTypeHeaderValue("application/xml") } }, "xsd", xsdName);
        form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes(xsl)) { Headers = { ContentType = new MediaTypeHeaderValue("application/xml") } }, "xsl", xslName);

        return form;
    }

    private async Task<JsonElement[]> VersionsAsync(HttpClient client) =>
        [.. (await (await client.GetAsync("/api/schemas", Ct)).JsonAsync()).EnumerateArray()];

    [Fact]
    public async Task Built_in_versions_are_seeded_newest_first()
    {
        var client = await factory.SignedInAsync();

        var versions = await VersionsAsync(client);

        Assert.Equal(["01.07", "01.06", "01.05", "01.03"], versions.Select(version => version.GetProperty("version").GetString()).Where(version => version!.StartsWith("01.")));
        Assert.All(versions, version => Assert.True(version.GetProperty("canDelete").GetBoolean()));
    }

    [Fact]
    public async Task Element_description_for_form_building()
    {
        var client = await factory.SignedInAsync();
        var id = (await VersionsAsync(client)).First(version => version.GetProperty("version").GetString() == "01.07").GetProperty("id").GetInt32();

        var root = await (await client.GetAsync($"/api/schemas/{id}/elements", Ct)).JsonAsync();
        var document = await (await client.GetAsync($"/api/schemas/{id}/elements?path=/ExplanatoryNote[1]/ProjectDecisionDocuments[1]/Document[2]", Ct)).JsonAsync();

        Assert.Equal("ExplanatoryNote", root.GetProperty("name").GetString());
        Assert.Equal("sequence", root.GetProperty("complex").GetProperty("content").GetProperty("kind").GetString());
        Assert.Equal("ExplanatoryNote/ProjectDecisionDocuments/Document", document.GetProperty("path").GetString());
        var items = document.GetProperty("complex").GetProperty("content").GetProperty("items").EnumerateArray().ToList();
        var choice = items.Single(item => item.GetProperty("kind").GetString() == "choice");
        Assert.Contains(choice.GetProperty("items").EnumerateArray(), option => option.GetProperty("element").GetProperty("name").GetString() == "Link");
        var date = items.Where(item => item.GetProperty("kind").GetString() == "element").Select(item => item.GetProperty("element")).Single(element => element.GetProperty("name").GetString() == "DocDate");
        Assert.Equal("Дата документа", date.GetProperty("label").GetString());
        Assert.Equal("date", date.GetProperty("value").GetProperty("baseType").GetString());
        Assert.Equal("ExplanatoryNote/ProjectDecisionDocuments/Document/DocDate", date.GetProperty("path").GetString());

        var missing = await client.GetAsync($"/api/schemas/{id}/elements?path=ExplanatoryNote/Nope", Ct);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal("В схеме нет элемента «ExplanatoryNote/Nope»", (await missing.JsonAsync()).GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Admin_uploads_toggles_downloads_and_deletes_version()
    {
        var admin = await factory.SignedInAsync();

        var uploaded = await admin.PostAsync("/api/schemas", Upload(TestXsd("99.01"), TestXsl), Ct);
        Assert.True(uploaded.StatusCode == HttpStatusCode.OK, await uploaded.Content.ReadAsStringAsync(Ct));
        var version = await uploaded.JsonAsync();
        Assert.Equal("99.01", version.GetProperty("version").GetString());
        var id = version.GetProperty("id").GetInt32();

        var duplicate = await admin.PostAsync("/api/schemas", Upload(TestXsd("99.01"), TestXsl), Ct);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal("Версия схемы 99.01 уже загружена", (await duplicate.JsonAsync()).GetProperty("detail").GetString());

        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsJsonAsync($"/api/schemas/{id}/active", new { isActive = false }, Http.Json, Ct)).StatusCode);
        var active = await (await admin.GetAsync("/api/schemas?active=true", Ct)).JsonAsync();
        Assert.DoesNotContain(active.EnumerateArray(), item => item.GetProperty("id").GetInt32() == id);

        var file = await admin.GetAsync($"/api/schemas/{id}/xsd", Ct);
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        Assert.Equal("explanatorynote-99-01.xsd", file.Content.Headers.ContentDisposition?.FileNameStar ?? file.Content.Headers.ContentDisposition?.FileName);
        Assert.Contains("fixed=\"99.01\"", await file.Content.ReadAsStringAsync(Ct));

        Assert.Equal("Заголовок", (await (await admin.GetAsync($"/api/schemas/{id}/elements?path=ExplanatoryNote/Title", Ct)).JsonAsync()).GetProperty("label").GetString());

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/schemas/{id}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/schemas/{id}/elements", Ct)).StatusCode);
    }

    [Fact]
    public async Task Broken_files_are_rejected_with_readable_errors()
    {
        var admin = await factory.SignedInAsync();

        var badXsd = await admin.PostAsync("/api/schemas", Upload("<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"><xs:element name=\"ExplanatoryNote\" type=\"tNope\"/></xs:schema>", TestXsl), Ct);
        var badXsl = await admin.PostAsync("/api/schemas", Upload(TestXsd("99.02"), "<xsl:stylesheet version=\"1.0\" xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\"><xsl:template match=\"/\"><xsl:nope/></xsl:template></xsl:stylesheet>"), Ct);
        var wrongExtension = await admin.PostAsync("/api/schemas", Upload(TestXsd("99.03"), TestXsl, xsdName: "schema.txt"), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, badXsd.StatusCode);
        Assert.StartsWith("Строка 1", (await badXsd.JsonAsync()).GetProperty("errors").GetProperty("xsd")[0].GetString());
        Assert.Equal(HttpStatusCode.BadRequest, badXsl.StatusCode);
        Assert.True((await badXsl.JsonAsync()).GetProperty("errors").TryGetProperty("xsl", out _));
        Assert.Equal("Нужен файл .xsd", (await wrongExtension.JsonAsync()).GetProperty("errors").GetProperty("xsd")[0].GetString());
    }

    [Fact]
    public async Task Regular_user_reads_but_cannot_manage_schemas()
    {
        var admin = await factory.SignedInAsync();
        await admin.PostAsJsonAsync("/api/users", new { login = "reader", password = "Read12345", lastName = "Читатель", firstName = "Иван" }, Http.Json, Ct);
        var user = await factory.SignedInAsync("reader", "Read12345");

        Assert.Equal(HttpStatusCode.OK, (await user.GetAsync("/api/schemas", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.PostAsync("/api/schemas", Upload(TestXsd("99.04"), TestXsl), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.DeleteAsync("/api/schemas/1", Ct)).StatusCode);
    }
}
