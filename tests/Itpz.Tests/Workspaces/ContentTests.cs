using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Itpz.Tests.Infrastructure;

namespace Itpz.Tests.Workspaces;

public sealed class ContentTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<JsonElement> NodeAsync(HttpClient client, string id, string path = "") =>
        await (await client.GetAsync($"/api/workspaces/{id}/content?path={Uri.EscapeDataString(path)}", Ct)).JsonAsync();

    private async Task<HttpResponseMessage> SaveAsync(HttpClient client, string id, string path, object body) =>
        await client.PutAsJsonAsync($"/api/workspaces/{id}/content?path={Uri.EscapeDataString(path)}", body, Http.Json, Ct);

    [Fact]
    public async Task Root_fields_and_sections_are_saved_in_schema_order()
    {
        var client = await factory.UserAsync("ct-order");
        var id = (await client.CreateWorkspaceAsync()).GetProperty("id").GetString()!;
        var root = await NodeAsync(client, id);
        Assert.Equal("/ExplanatoryNote[1]", root.GetProperty("path").GetString());
        Assert.Equal("01.07", root.GetProperty("attributes").GetProperty("SchemaVersion").GetString());

        // Порядок в запросе нарушен намеренно: сервер расставит элементы по схеме.
        var saved = await SaveAsync(client, id, "/ExplanatoryNote[1]", new
        {
            fingerprint = root.GetProperty("fingerprint").GetString(),
            items = new object[]
            {
                new { name = "ProjectDecisionDocuments" },
                new { name = "ExplanatoryNoteYear", value = " 2026 " },
                new { name = "ExplanatoryNoteNumber", value = "ПЗ-1" },
                new { name = "UsedAbbreviations", value = (string?)null },
            },
        });

        Assert.True(saved.StatusCode == HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
        var items = (await saved.JsonAsync()).GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(["ExplanatoryNoteNumber", "ExplanatoryNoteYear", "UsedAbbreviations", "ProjectDecisionDocuments"], items.Select(item => item.GetProperty("name").GetString()));
        Assert.Equal("2026", items[1].GetProperty("value").GetString());
        Assert.True(items[3].GetProperty("isSection").GetBoolean());
        Assert.Equal("/ExplanatoryNote[1]/ProjectDecisionDocuments[1]", items[3].GetProperty("path").GetString());
    }

    [Fact]
    public async Task Repeated_choice_keeps_both_options_in_the_users_order()
    {
        var client = await factory.UserAsync("ct-repeat");
        var id = (await client.CreateWorkspaceAsync()).GetProperty("id").GetString()!;
        var root = await NodeAsync(client, id);

        // Застройщик и технический заказчик - повторяемый выбор: можно оба, порядок - как задал пользователь.
        var saved = await SaveAsync(client, id, "/ExplanatoryNote[1]", new
        {
            fingerprint = root.GetProperty("fingerprint").GetString(),
            items = new object[]
            {
                new { name = "ExplanatoryNoteNumber", value = "ПЗ-1" },
                new { name = "TechnicalCustomer" },
                new { name = "Developer" },
                new { name = "TechnicalCustomer" },
            },
        });

        Assert.True(saved.StatusCode == HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
        var names = (await saved.JsonAsync()).GetProperty("items").EnumerateArray().Select(item => item.GetProperty("name").GetString()).ToList();
        Assert.Equal(["ExplanatoryNoteNumber", "TechnicalCustomer", "Developer", "TechnicalCustomer"], names);
    }

    [Fact]
    public async Task Wrapper_section_is_titled_by_its_single_inner_section_and_marked_filled()
    {
        var client = await factory.UserAsync("ct-wrapper");
        var id = (await client.CreateWorkspaceAsync()).GetProperty("id").GetString()!;
        var root = await NodeAsync(client, id);
        await SaveAsync(client, id, "", new { fingerprint = root.GetProperty("fingerprint").GetString(), items = new[] { new { name = "Signers" } } });

        const string signers = "/ExplanatoryNote[1]/Signers[1]";
        var wrapper = await NodeAsync(client, id, signers);
        await SaveAsync(client, id, signers, new { fingerprint = wrapper.GetProperty("fingerprint").GetString(), items = new[] { new { name = "ChiefProjectEngineer" } } });

        // Пустой раздел - не заполнен и без названия.
        var empty = (await NodeAsync(client, id)).GetProperty("items").EnumerateArray().Single(item => item.GetProperty("name").GetString() == "Signers");
        Assert.False(empty.GetProperty("filled").GetBoolean());

        const string engineer = signers + "/ChiefProjectEngineer[1]";
        var person = await NodeAsync(client, id, engineer);
        var saved = await SaveAsync(client, id, engineer, new
        {
            fingerprint = person.GetProperty("fingerprint").GetString(),
            items = new[] { new { name = "Surname", value = "Сипаткин" }, new { name = "Name", value = "Владислав" } },
        });
        Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync(Ct));

        // Своих полей у «Лиц, подписавших документацию» нет: название - по главному инженеру, раздел заполнен.
        var item = (await NodeAsync(client, id)).GetProperty("items").EnumerateArray().Single(item => item.GetProperty("name").GetString() == "Signers");
        Assert.Equal("Сипаткин Владислав", item.GetProperty("title").GetString());
        Assert.True(item.GetProperty("filled").GetBoolean());
        Assert.Equal("Сипаткин Владислав", (await NodeAsync(client, id, signers)).GetProperty("trail")[0].GetString());
    }

    [Fact]
    public async Task Nested_sections_get_titles_and_can_be_removed()
    {
        var client = await factory.UserAsync("ct-nested");
        var id = (await client.CreateWorkspaceAsync()).GetProperty("id").GetString()!;
        var root = await NodeAsync(client, id);
        await SaveAsync(client, id, "", new { fingerprint = root.GetProperty("fingerprint").GetString(), items = new[] { new { name = "ProjectDecisionDocuments" } } });

        const string documents = "/ExplanatoryNote[1]/ProjectDecisionDocuments[1]";
        var list = await NodeAsync(client, id, documents);
        await SaveAsync(client, id, documents, new { fingerprint = list.GetProperty("fingerprint").GetString(), items = new[] { new { name = "Document" }, new { name = "Document" } } });

        var second = await NodeAsync(client, id, documents + "/Document[2]");
        var savedDocument = await SaveAsync(client, id, documents + "/Document[2]", new
        {
            fingerprint = second.GetProperty("fingerprint").GetString(),
            items = new[] { new { name = "DocName", value = "Градостроительный план" }, new { name = "DocNumber", value = "РФ-02" } },
        });
        Assert.Equal(HttpStatusCode.OK, savedDocument.StatusCode);

        list = await NodeAsync(client, id, documents);
        var titles = list.GetProperty("items").EnumerateArray().Select(item => item.TryGetProperty("title", out var title) && title.ValueKind == JsonValueKind.String ? title.GetString() : null).ToList();
        Assert.Equal([null, "Градостроительный план № РФ-02"], titles);
        Assert.Equal("Градостроительный план № РФ-02", (await NodeAsync(client, id, documents + "/Document[2]")).GetProperty("trail")[1].GetString());

        // Оставляем только второй документ: он становится первым и сохраняет содержимое.
        var kept = await SaveAsync(client, id, documents, new
        {
            fingerprint = list.GetProperty("fingerprint").GetString(),
            items = new[] { new { name = "Document", keep = documents + "/Document[2]" } },
        });
        var item = Assert.Single((await kept.JsonAsync()).GetProperty("items").EnumerateArray());
        Assert.Equal(documents + "/Document[1]", item.GetProperty("path").GetString());
        Assert.Equal("Градостроительный план № РФ-02", item.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Stale_fingerprint_conflicts_but_other_sections_save_independently()
    {
        var client = await factory.UserAsync("ct-race");
        var id = (await client.CreateWorkspaceAsync()).GetProperty("id").GetString()!;
        var root = await NodeAsync(client, id);
        await SaveAsync(client, id, "", new
        {
            fingerprint = root.GetProperty("fingerprint").GetString(),
            items = new[] { new { name = "ProjectDecisionDocuments" }, new { name = "ProjectInitialDocuments" } },
        });

        const string decisions = "/ExplanatoryNote[1]/ProjectDecisionDocuments[1]";
        const string initial = "/ExplanatoryNote[1]/ProjectInitialDocuments[1]";
        var first = await NodeAsync(client, id, decisions);
        var secondTab = await NodeAsync(client, id, decisions);
        var otherSection = await NodeAsync(client, id, initial);

        Assert.Equal(HttpStatusCode.OK, (await SaveAsync(client, id, decisions, new { fingerprint = first.GetProperty("fingerprint").GetString(), items = new[] { new { name = "Document" } } })).StatusCode);

        var stale = await SaveAsync(client, id, decisions, new { fingerprint = secondTab.GetProperty("fingerprint").GetString(), items = Array.Empty<object>() });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.StartsWith("Этот раздел только что изменил", (await stale.JsonAsync()).GetProperty("detail").GetString());

        Assert.Equal(HttpStatusCode.OK, (await SaveAsync(client, id, initial, new { fingerprint = otherSection.GetProperty("fingerprint").GetString(), items = new[] { new { name = "Document" } } })).StatusCode);
    }

    [Fact]
    public async Task Parent_fields_save_after_a_nested_section_was_edited()
    {
        var client = await factory.UserAsync("ct-parent");
        var id = (await client.CreateWorkspaceAsync()).GetProperty("id").GetString()!;
        var root = await NodeAsync(client, id);
        var added = await SaveAsync(client, id, "", new { fingerprint = root.GetProperty("fingerprint").GetString(), items = new[] { new { name = "Signers" } } });
        var rootFingerprint = (await added.JsonAsync()).GetProperty("fingerprint").GetString();

        // Правка вложенного раздела (как на одной странице вида «Документ»)...
        const string signers = "/ExplanatoryNote[1]/Signers[1]";
        var wrapper = await NodeAsync(client, id, signers);
        Assert.Equal(HttpStatusCode.OK, (await SaveAsync(client, id, signers, new { fingerprint = wrapper.GetProperty("fingerprint").GetString(), items = new[] { new { name = "ChiefProjectEngineer" } } })).StatusCode);

        // ...не мешает сохранить поля самого раздела с отпечатком, полученным до неё, и вложенное не теряется.
        var saved = await SaveAsync(client, id, "", new
        {
            fingerprint = rootFingerprint,
            items = new object[] { new { name = "ExplanatoryNoteNumber", value = "ПЗ-1" }, new { name = "Signers", keep = signers } },
        });
        Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync(Ct));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/workspaces/{id}/content?path={Uri.EscapeDataString(signers + "/ChiefProjectEngineer[1]")}", Ct)).StatusCode);

        // Изменение полей самого раздела по-прежнему замечается.
        var stale = await SaveAsync(client, id, "", new { fingerprint = rootFingerprint, items = new object[] { new { name = "ExplanatoryNoteNumber", value = "ПЗ-2" }, new { name = "Signers", keep = signers } } });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
    }

    [Fact]
    public async Task Unknown_elements_limits_and_fields_are_rejected()
    {
        var client = await factory.UserAsync("ct-invalid");
        var id = (await client.CreateWorkspaceAsync()).GetProperty("id").GetString()!;
        var fingerprint = (await NodeAsync(client, id)).GetProperty("fingerprint").GetString();

        var unknown = await SaveAsync(client, id, "", new { fingerprint, items = new[] { new { name = "Nope" } } });
        var tooMany = await SaveAsync(client, id, "", new { fingerprint, items = new[] { new { name = "UsedNorms" }, new { name = "UsedNorms" } } });
        var badAttribute = await SaveAsync(client, id, "", new { fingerprint, attributes = new Dictionary<string, string> { ["Color"] = "red" } });
        var missing = await NodeAsync(client, id, "/ExplanatoryNote[1]/UsedNorms[1]");

        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        Assert.True((await unknown.JsonAsync()).GetProperty("errors").TryGetProperty("items[0].name", out _));
        Assert.Contains("не больше 1", (await tooMany.JsonAsync()).GetProperty("errors").GetProperty("items")[0].GetString());
        Assert.Equal(HttpStatusCode.BadRequest, badAttribute.StatusCode);
        Assert.Equal(404, missing.GetProperty("status").GetInt32());
    }

    [Fact]
    public async Task Fixed_version_attribute_cannot_be_changed_and_readers_cannot_save()
    {
        var owner = await factory.UserAsync("ct-fixed");
        var reader = await factory.UserAsync("ct-reader");
        var id = (await owner.CreateWorkspaceAsync(isPublic: true)).GetProperty("id").GetString()!;
        var root = await NodeAsync(owner, id);

        var saved = await (await SaveAsync(owner, id, "", new
        {
            fingerprint = root.GetProperty("fingerprint").GetString(),
            attributes = new Dictionary<string, string> { ["SchemaVersion"] = "99.99", ["AccessRestriction"] = "ДСП" },
        })).JsonAsync();

        Assert.Equal("01.07", saved.GetProperty("attributes").GetProperty("SchemaVersion").GetString());
        Assert.Equal("ДСП", saved.GetProperty("attributes").GetProperty("AccessRestriction").GetString());
        var readerView = await NodeAsync(reader, id);
        Assert.False(readerView.GetProperty("canEdit").GetBoolean());
        Assert.Equal(HttpStatusCode.Forbidden, (await SaveAsync(reader, id, "", new { fingerprint = readerView.GetProperty("fingerprint").GetString() })).StatusCode);
    }
}
