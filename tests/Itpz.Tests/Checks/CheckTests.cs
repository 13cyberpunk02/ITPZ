using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Itpz.Tests.Infrastructure;
using Itpz.Tests.Workspaces;

namespace Itpz.Tests.Checks;

public sealed class CheckTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Root = "/ExplanatoryNote[1]";
    private const string Documents = Root + "/ProjectDecisionDocuments[1]";

    private CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<JsonElement> NodeAsync(HttpClient client, string id, string path) =>
        await (await client.GetAsync($"/api/workspaces/{id}/content?path={Uri.EscapeDataString(path)}", Ct)).JsonAsync();

    private async Task<JsonElement> SaveAsync(HttpClient client, string id, string path, object[] items)
    {
        var fingerprint = (await NodeAsync(client, id, path)).GetProperty("fingerprint").GetString();
        var response = await client.PutAsJsonAsync($"/api/workspaces/{id}/content?path={Uri.EscapeDataString(path)}", new { fingerprint, items }, Http.Json, Ct);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));

        return await response.JsonAsync();
    }

    private static List<string> Messages(JsonElement problems) =>
        [.. problems.EnumerateArray().Select(problem => problem.GetProperty("message").GetString()!)];

    [Fact]
    public async Task Empty_note_lists_missing_sections_in_plain_russian()
    {
        var client = await factory.UserAsync("chk-empty");
        var id = (await client.CreateWorkspaceAsync()).GetProperty("id").GetString()!;

        var report = await (await client.PostAsync($"/api/workspaces/{id}/checks", null, Ct)).JsonAsync();

        Assert.False(report.GetProperty("isValid").GetBoolean());
        var problems = report.GetProperty("problems").EnumerateArray().ToList();
        Assert.All(problems, problem => Assert.Equal(Root, problem.GetProperty("section").GetString()));
        Assert.All(problems, problem => Assert.Equal("Общие сведения", problem.GetProperty("sectionLabel").GetString()));
        var messages = problems.Select(problem => problem.GetProperty("message").GetString()!).ToList();
        Assert.Contains(messages, message => message.StartsWith("Не заполнено «", StringComparison.Ordinal));
        Assert.Contains(messages, message => message.StartsWith("Нужно заполнить одно из: «", StringComparison.Ordinal));
        Assert.DoesNotContain(messages, message => Regex.IsMatch(message, @"\b(the|element|invalid|expected)\b", RegexOptions.IgnoreCase));

        var stored = await (await client.GetAsync($"/api/workspaces/{id}/checks", Ct)).JsonAsync();
        Assert.Equal(report.GetProperty("total").GetInt32(), stored.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Field_errors_point_to_field_and_disappear_after_fix()
    {
        var client = await factory.UserAsync("chk-field");
        var id = (await client.CreateWorkspaceAsync()).GetProperty("id").GetString()!;

        var saved = await SaveAsync(client, id, Root, [new { name = "ExplanatoryNoteNumber", value = "ПЗ-1" }, new { name = "ExplanatoryNoteYear", value = "двадцать" }]);

        var yearProblem = saved.GetProperty("problems").EnumerateArray().Single(problem => problem.GetProperty("path").GetString() == Root + "/ExplanatoryNoteYear[1]");
        Assert.EndsWith(": нужно целое число", yearProblem.GetProperty("message").GetString());

        saved = await SaveAsync(client, id, Root, [new { name = "ExplanatoryNoteNumber", value = "ПЗ-1" }, new { name = "ExplanatoryNoteYear", value = "2026" }]);
        Assert.DoesNotContain(saved.GetProperty("problems").EnumerateArray(), problem => problem.GetProperty("path").GetString()!.Contains("ExplanatoryNoteYear"));
    }

    [Fact]
    public async Task Nested_document_problems_are_counted_on_parent_and_labelled()
    {
        var client = await factory.UserAsync("chk-nested");
        var id = (await client.CreateWorkspaceAsync()).GetProperty("id").GetString()!;
        await SaveAsync(client, id, Root, [new { name = "ProjectDecisionDocuments" }]);
        await SaveAsync(client, id, Documents, [new { name = "Document" }]);

        var document = await SaveAsync(client, id, Documents + "/Document[1]",
        [
            new { name = "DocType", value = "нет-такого" },
            new { name = "DocName", value = "Градостроительный план" },
            new { name = "DocDate", value = "31.12.2026" },
        ]);

        var messages = Messages(document.GetProperty("problems"));
        Assert.Contains(messages, message => message.EndsWith("значение «нет-такого» не из списка допустимых", StringComparison.Ordinal));
        Assert.Contains(messages, message => message.EndsWith("нужна дата в виде ГГГГ-ММ-ДД", StringComparison.Ordinal));
        Assert.Contains(messages, message => message.StartsWith("Нужно заполнить одно из:", StringComparison.Ordinal));

        var report = await (await client.GetAsync($"/api/workspaces/{id}/checks", Ct)).JsonAsync();
        var labels = report.GetProperty("problems").EnumerateArray().Select(problem => problem.GetProperty("sectionLabel").GetString()).ToHashSet();
        Assert.Contains("Документ №1 «Градостроительный план»", labels);

        var root = await NodeAsync(client, id, Root);
        var documentsItem = root.GetProperty("items").EnumerateArray().Single(item => item.GetProperty("name").GetString() == "ProjectDecisionDocuments");
        Assert.True(documentsItem.GetProperty("problemCount").GetInt32() >= 3);
    }

    [Fact]
    public async Task Readers_can_check_public_workspace()
    {
        var owner = await factory.UserAsync("chk-owner");
        var reader = await factory.UserAsync("chk-reader");
        var id = (await owner.CreateWorkspaceAsync(isPublic: true)).GetProperty("id").GetString()!;

        Assert.Equal(HttpStatusCode.OK, (await reader.PostAsync($"/api/workspaces/{id}/checks", null, Ct)).StatusCode);
        var workspace = await (await reader.GetAsync($"/api/workspaces/{id}", Ct)).JsonAsync();
        Assert.True(workspace.GetProperty("errorCount").GetInt32() > 0);
        Assert.NotEqual(JsonValueKind.Null, workspace.GetProperty("validatedAt").ValueKind);
    }
}
