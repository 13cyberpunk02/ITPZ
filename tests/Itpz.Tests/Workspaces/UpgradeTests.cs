using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Xml.Linq;
using Itpz.Application.Common.Results;
using Itpz.Application.Common.Schemas;
using Itpz.Application.Features.Upgrades;
using Itpz.Infrastructure.Schemas;
using Itpz.Tests.Infrastructure;

namespace Itpz.Tests.Workspaces;

public sealed class UpgradeTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly Lazy<SchemaModel> V0106 = new(() => Compile("explanatorynote-01-06"));
    private static readonly Lazy<SchemaModel> V0107 = new(() => Compile("explanatorynote-01-07"));

    private CancellationToken Ct => TestContext.Current.CancellationToken;

    private static SchemaModel Compile(string name) => SchemaCompiler.Compile(BuiltInSchemas.All().Single(schema => schema.Name == name).Xsd) switch
    {
        SchemaModel model => model,
        var other => throw new Xunit.Sdk.XunitException($"Схема {name} не компилируется: {other}"),
    };

    [Fact]
    public void Same_schema_moves_everything_and_keeps_schema_order()
    {
        var source = XDocument.Parse("""
            <ExplanatoryNote SchemaVersion="01.07">
              <ExplanatoryNoteYear>2026</ExplanatoryNoteYear>
              <ExplanatoryNoteNumber>ПЗ-1</ExplanatoryNoteNumber>
            </ExplanatoryNote>
            """);

        var result = NoteConverter.Convert(source, V0107.Value, V0107.Value);

        Assert.Empty(result.Lost);
        Assert.Equal(2, result.Moved);
        Assert.Equal(["ExplanatoryNoteNumber", "ExplanatoryNoteYear"], result.Document.Root!.Elements().Select(element => element.Name.LocalName));
    }

    [Fact]
    public void Values_without_a_place_in_the_new_version_are_listed_not_dropped_silently()
    {
        var source = XDocument.Parse("""
            <ExplanatoryNote SchemaVersion="01.06">
              <ExplanatoryNoteNumber>ПЗ-2</ExplanatoryNoteNumber>
              <NoSuchSection><Inner>важное значение</Inner></NoSuchSection>
            </ExplanatoryNote>
            """);

        var result = NoteConverter.Convert(source, V0106.Value, V0107.Value);

        Assert.Equal("01.07", result.Document.Root!.Attribute("SchemaVersion")!.Value);
        Assert.Equal("ПЗ-2", result.Document.Root.Element("ExplanatoryNoteNumber")!.Value);
        var lost = Assert.Single(result.Lost);
        Assert.Equal("важное значение", lost.Value);
        Assert.Equal("/ExplanatoryNote[1]/NoSuchSection[1]/Inner[1]", lost.Path);
    }

    private async Task<string> CreateOnAsync(HttpClient client, string version)
    {
        var response = await client.PostAsJsonAsync("/api/workspaces", new
        {
            name = "Старая котельная",
            code = "ИТ-UP",
            type = "IndustrialObject",
            formatId = await client.FormatIdAsync(version),
        }, Http.Json, Ct);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));

        return (await response.JsonAsync()).GetProperty("id").GetString()!;
    }

    [Fact]
    public async Task Project_moves_to_a_new_version_and_can_be_returned_back()
    {
        var client = await factory.UserAsync("up-flow");
        var id = await CreateOnAsync(client, "01.06");
        var root = await (await client.GetAsync($"/api/workspaces/{id}/content", Ct)).JsonAsync();
        var saved = await client.PutAsJsonAsync($"/api/workspaces/{id}/content", new
        {
            fingerprint = root.GetProperty("fingerprint").GetString(),
            items = new[] { new { name = "ExplanatoryNoteNumber", value = "ПЗ-01.06" }, new { name = "ExplanatoryNoteYear", value = "2025" } },
        }, Http.Json, Ct);
        Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync(Ct));
        var target = await client.FormatIdAsync("01.07");

        // Просмотр ничего не меняет.
        var preview = await (await client.GetAsync($"/api/workspaces/{id}/upgrade/preview?formatId={target}", Ct)).JsonAsync();
        Assert.Equal("01.06", preview.GetProperty("from").GetProperty("version").GetString());
        Assert.Equal("01.07", preview.GetProperty("to").GetProperty("version").GetString());
        Assert.Equal(2, preview.GetProperty("moved").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/workspaces/{id}/upgrade", Ct)).StatusCode);

        var moved = await client.PostAsJsonAsync($"/api/workspaces/{id}/upgrade", new { formatId = target }, Http.Json, Ct);
        Assert.True(moved.IsSuccessStatusCode, await moved.Content.ReadAsStringAsync(Ct));
        var workspace = await moved.JsonAsync();
        Assert.Equal("01.07", workspace.GetProperty("format").GetProperty("version").GetString());
        Assert.Equal("01.06", workspace.GetProperty("upgradedFrom").GetProperty("version").GetString());

        var note = await client.GetStringAsync($"/api/workspaces/{id}/content/xml", Ct);
        Assert.Contains("SchemaVersion=\"01.07\"", note);
        Assert.Contains("ПЗ-01.06", note);

        var old = await client.GetStringAsync($"/api/workspaces/{id}/upgrade/note", Ct);
        Assert.Contains("SchemaVersion=\"01.06\"", old);

        var backup = await (await client.GetAsync($"/api/workspaces/{id}/upgrade", Ct)).JsonAsync();
        Assert.Equal("01.06", backup.GetProperty("from").GetProperty("version").GetString());
        Assert.Equal(JsonValueKind.Array, backup.GetProperty("lost").ValueKind);

        // Повторный перевод на ту же версию - понятная ошибка.
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/workspaces/{id}/upgrade", new { formatId = target }, Http.Json, Ct)).StatusCode);

        var back = await (await client.PostAsync($"/api/workspaces/{id}/upgrade/revert", null, Ct)).JsonAsync();
        Assert.Equal("01.06", back.GetProperty("format").GetProperty("version").GetString());
        Assert.Equal(JsonValueKind.Null, back.GetProperty("upgradedFrom").ValueKind);
        Assert.Contains("SchemaVersion=\"01.06\"", await client.GetStringAsync($"/api/workspaces/{id}/content/xml", Ct));
    }

    [Fact]
    public async Task Dismissed_upgrade_cannot_be_reverted_and_others_cannot_upgrade()
    {
        var client = await factory.UserAsync("up-dismiss");
        var id = await CreateOnAsync(client, "01.06");
        var target = await client.FormatIdAsync("01.07");
        Assert.True((await client.PostAsJsonAsync($"/api/workspaces/{id}/upgrade", new { formatId = target }, Http.Json, Ct)).IsSuccessStatusCode);

        var stranger = await factory.UserAsync("up-stranger");
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.PostAsync($"/api/workspaces/{id}/upgrade/revert", null, Ct)).StatusCode);

        Assert.True((await client.DeleteAsync($"/api/workspaces/{id}/upgrade", Ct)).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"/api/workspaces/{id}/upgrade/revert", null, Ct)).StatusCode);
    }
}
