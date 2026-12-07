using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Itpz.Tests.Infrastructure;

namespace Itpz.Tests.Workspaces;

public sealed class WorkspaceTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Id(JsonElement workspace) => workspace.GetProperty("id").GetString()!;

    [Fact]
    public async Task Created_workspace_has_empty_note_of_chosen_format()
    {
        var owner = await factory.UserAsync("ws-owner");

        var workspace = await owner.CreateWorkspaceAsync();

        Assert.Equal("Draft", workspace.GetProperty("status").GetString());
        Assert.Equal("01.07", workspace.GetProperty("format").GetProperty("version").GetString());
        Assert.Equal("Петров ws-owner", workspace.GetProperty("owner").GetProperty("name").GetString());
        Assert.True(workspace.GetProperty("canEdit").GetBoolean());
        var xml = await (await owner.GetAsync($"/api/workspaces/{Id(workspace)}/content/xml", Ct)).Content.ReadAsStringAsync(Ct);
        Assert.Contains("xsi:noNamespaceSchemaLocation=\"explanatorynote-01-07.xsd\" SchemaVersion=\"01.07\"", xml);
    }

    [Fact]
    public async Task Validation_and_inactive_format_are_reported_per_field()
    {
        var owner = await factory.UserAsync("ws-valid");

        var empty = await owner.PostAsJsonAsync("/api/workspaces", new { name = "", type = "LinearObject" }, Http.Json, Ct);
        var unknownFormat = await owner.PostAsJsonAsync("/api/workspaces", new { name = "А", type = "LinearObject", formatId = 9999 }, Http.Json, Ct);

        var errors = (await empty.JsonAsync()).GetProperty("errors");
        Assert.True(errors.TryGetProperty("name", out _));
        Assert.Equal("Выберите версию формата записки или шаблон", errors.GetProperty("formatId")[0].GetString());
        Assert.Equal(HttpStatusCode.BadRequest, unknownFormat.StatusCode);
    }

    [Fact]
    public async Task Private_workspace_is_hidden_public_is_read_only_for_others()
    {
        var owner = await factory.UserAsync("ws-a");
        var other = await factory.UserAsync("ws-b");
        var hidden = await owner.CreateWorkspaceAsync("Закрытый");
        var shared = await owner.CreateWorkspaceAsync("Открытый", isPublic: true);

        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/workspaces/{Id(hidden)}", Ct)).StatusCode);
        var visible = await (await other.GetAsync($"/api/workspaces/{Id(shared)}", Ct)).JsonAsync();
        Assert.False(visible.GetProperty("canEdit").GetBoolean());

        var edit = await other.PutAsJsonAsync($"/api/workspaces/{Id(shared)}", new { name = "Чужое", type = "LinearObject", isPublic = true }, Http.Json, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, edit.StatusCode);

        var list = await (await other.GetAsync("/api/workspaces?scope=Shared&search=крыт", Ct)).JsonAsync();
        var names = list.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("name").GetString()).ToList();
        Assert.Contains("Открытый", names);
        Assert.DoesNotContain("Закрытый", names);
    }

    [Fact]
    public async Task Done_workspace_is_read_only_until_admin_reopens_it()
    {
        var owner = await factory.UserAsync("ws-done");
        var admin = await factory.SignedInAsync();
        var id = Id(await owner.CreateWorkspaceAsync());

        var done = await (await owner.PutAsJsonAsync($"/api/workspaces/{id}/stage", new { status = "Done" }, Http.Json, Ct)).JsonAsync();
        Assert.False(done.GetProperty("canEdit").GetBoolean());

        var edit = await owner.PutAsJsonAsync($"/api/workspaces/{id}", new { name = "Новое", type = "LinearObject", isPublic = false }, Http.Json, Ct);
        Assert.Equal(HttpStatusCode.Conflict, edit.StatusCode);
        Assert.StartsWith("Проект завершён", (await edit.JsonAsync()).GetProperty("detail").GetString());

        Assert.Equal(HttpStatusCode.Forbidden, (await owner.PutAsJsonAsync($"/api/workspaces/{id}/stage", new { status = "Draft" }, Http.Json, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/workspaces/{id}/stage", new { status = "Draft" }, Http.Json, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.PutAsJsonAsync($"/api/workspaces/{id}", new { name = "Новое", type = "LinearObject", isPublic = false }, Http.Json, Ct)).StatusCode);
    }

    [Fact]
    public async Task Trash_restore_and_purge()
    {
        var owner = await factory.UserAsync("ws-trash");
        var admin = await factory.SignedInAsync();
        var id = Id(await owner.CreateWorkspaceAsync("В корзину"));

        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"/api/workspaces/{id}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsync($"/api/workspaces/{id}/trash", null, Ct)).StatusCode);

        var active = await (await owner.GetAsync("/api/workspaces?scope=Mine", Ct)).JsonAsync();
        var trash = await (await owner.GetAsync("/api/workspaces?scope=Mine&trash=true", Ct)).JsonAsync();
        Assert.DoesNotContain(active.GetProperty("items").EnumerateArray(), item => Id(item) == id);
        Assert.Contains(trash.GetProperty("items").EnumerateArray(), item => Id(item) == id);

        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsync($"/api/workspaces/{id}/restore", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsync($"/api/workspaces/{id}/trash", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.DeleteAsync($"/api/workspaces/{id}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/workspaces/{id}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync($"/api/workspaces/{id}", Ct)).StatusCode);
    }

    [Fact]
    public async Task Template_is_visible_to_everyone_and_copied_into_new_workspace()
    {
        var author = await factory.UserAsync("ws-tpl");
        var other = await factory.UserAsync("ws-tpl-user");
        var template = await author.CreateWorkspaceAsync("Шаблон котельной");
        var templateId = Id(template);
        var root = await (await author.GetAsync($"/api/workspaces/{templateId}/content", Ct)).JsonAsync();
        await author.PutAsJsonAsync($"/api/workspaces/{templateId}/content", new
        {
            fingerprint = root.GetProperty("fingerprint").GetString(),
            items = new[] { new { name = "ExplanatoryNoteNumber", value = "ПЗ-7" } },
        }, Http.Json, Ct);
        await author.PutAsJsonAsync($"/api/workspaces/{templateId}/stage", new { status = "Template" }, Http.Json, Ct);

        var templates = await (await other.GetAsync("/api/workspaces?scope=Templates", Ct)).JsonAsync();
        Assert.Contains(templates.GetProperty("items").EnumerateArray(), item => Id(item) == templateId);

        var copy = await (await other.PostAsJsonAsync("/api/workspaces", new { name = "По шаблону", type = "IndustrialObject", templateId }, Http.Json, Ct)).JsonAsync();
        var xml = await (await other.GetAsync($"/api/workspaces/{Id(copy)}/content/xml", Ct)).Content.ReadAsStringAsync(Ct);
        Assert.Contains("ПЗ-7", xml);
        Assert.Equal("Петров ws-tpl-user", copy.GetProperty("owner").GetProperty("name").GetString());
    }

    [Fact]
    public async Task Admin_transfers_workspace_to_another_owner()
    {
        var from = await factory.UserAsync("ws-from");
        var to = await factory.UserAsync("ws-to");
        var admin = await factory.SignedInAsync();
        var id = Id(await from.CreateWorkspaceAsync());
        var toId = (await (await to.GetAsync("/api/session", Ct)).JsonAsync()).GetProperty("id").GetString();

        var moved = await (await admin.PutAsJsonAsync($"/api/workspaces/{id}/owner", new { ownerId = toId }, Http.Json, Ct)).JsonAsync();

        Assert.Equal(toId, moved.GetProperty("owner").GetProperty("id").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await from.GetAsync($"/api/workspaces/{id}", Ct)).StatusCode);
        // Бывший владелец проект больше не видит.
        Assert.Equal(HttpStatusCode.NotFound, (await from.PutAsJsonAsync($"/api/workspaces/{id}/owner", new { ownerId = toId }, Http.Json, Ct)).StatusCode);
    }

    [Fact]
    public async Task Owner_hands_own_workspace_to_a_colleague_but_not_someone_elses()
    {
        var owner = await factory.UserAsync("ws-hand-owner");
        var colleague = await factory.UserAsync("ws-hand-colleague");
        var colleagueId = (await (await colleague.GetAsync("/api/session", Ct)).JsonAsync()).GetProperty("id").GetString();
        var shared = Id(await owner.CreateWorkspaceAsync("Открытый", isPublic: true));
        var own = Id(await owner.CreateWorkspaceAsync());

        // Открытый чужой проект виден, но передать его нельзя.
        Assert.Equal(HttpStatusCode.Forbidden, (await colleague.PutAsJsonAsync($"/api/workspaces/{shared}/owner", new { ownerId = colleagueId }, Http.Json, Ct)).StatusCode);

        var people = await (await owner.GetAsync("/api/people?search=ws-hand-coll", Ct)).JsonAsync();
        var person = Assert.Single(people.EnumerateArray());
        Assert.Equal(colleagueId, person.GetProperty("id").GetString());
        Assert.Equal("Петров ws-hand-colleague", person.GetProperty("name").GetString());
        Assert.False(person.TryGetProperty("email", out _));

        var moved = await (await owner.PutAsJsonAsync($"/api/workspaces/{own}/owner", new { ownerId = colleagueId }, Http.Json, Ct)).JsonAsync();
        Assert.Equal(colleagueId, moved.GetProperty("owner").GetProperty("id").GetString());
        Assert.True((await colleague.GetAsync($"/api/workspaces/{own}", Ct)).IsSuccessStatusCode);
    }
}
