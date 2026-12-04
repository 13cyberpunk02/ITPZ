using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Itpz.Tests.Infrastructure;
using Itpz.Tests.Workspaces;

namespace Itpz.Tests.Journal;

public sealed class JournalTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Root = "/ExplanatoryNote[1]";

    private CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<JsonElement> JournalAsync(HttpClient admin, string query) =>
        await (await admin.GetAsync($"/api/journal?{query}", Ct)).JsonAsync();

    private static string[] Titles(JsonElement page) =>
        page.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("title").GetString()!).ToArray();

    private async Task SaveAsync(HttpClient client, string id, string number)
    {
        var node = await (await client.GetAsync($"/api/workspaces/{id}/content?path={Uri.EscapeDataString(Root)}", Ct)).JsonAsync();
        (await client.PutAsJsonAsync($"/api/workspaces/{id}/content?path={Uri.EscapeDataString(Root)}",
            new { fingerprint = node.GetProperty("fingerprint").GetString(), items = new[] { new { name = "ExplanatoryNoteNumber", value = number } } }, Http.Json, Ct)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Journal_is_for_admins_only()
    {
        var user = await factory.UserAsync("journal-plain");

        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync("/api/journal", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync("/api/journal/export", Ct)).StatusCode);
    }

    [Fact]
    public async Task User_actions_are_listed_newest_first_and_repeated_saves_collapse()
    {
        var admin = await factory.SignedInAsync();
        var user = await factory.UserAsync("journal-actor");
        var me = await (await user.GetAsync("/api/session", Ct)).JsonAsync();
        var userId = me.GetProperty("id").GetString();

        var id = (await user.CreateWorkspaceAsync("Журнальный проект")).GetProperty("id").GetString()!;
        await SaveAsync(user, id, "ПЗ-1");
        await SaveAsync(user, id, "ПЗ-2");
        (await user.PostAsync($"/api/workspaces/{id}/checks", null, Ct)).EnsureSuccessStatusCode();
        (await user.GetAsync($"/api/workspaces/{id}/content/xml", Ct)).EnsureSuccessStatusCode();

        var page = await JournalAsync(admin, $"userId={userId}");

        Assert.Equal(["Скачан XML записки", "Проверка записки", "Изменён раздел записки", "Создан проект", "Вход в систему"], Titles(page));
        var save = page.GetProperty("items")[2];
        Assert.Equal("Журнальный проект", save.GetProperty("entity").GetString());
        Assert.Equal("Общие сведения", save.GetProperty("details").GetString());
        Assert.Equal("NoteChanged", save.GetProperty("type").GetString());

        var onlyNotes = await JournalAsync(admin, $"userId={userId}&type=NoteChanged&type=CheckRun");
        Assert.Equal(["Проверка записки", "Изменён раздел записки"], Titles(onlyNotes));

        var later = await JournalAsync(admin, $"userId={userId}&from={Uri.EscapeDataString(DateTimeOffset.UtcNow.AddMinutes(5).ToString("O"))}");
        Assert.Equal(0, later.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Failed_logins_are_recorded_with_the_attempted_login()
    {
        var admin = await factory.SignedInAsync();
        var response = await factory.Browser().LoginAsync("nobody-here", "wrong-password");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

        var page = await JournalAsync(admin, "type=LoginFailed&search=nobody-here");
        var entry = Assert.Single(page.GetProperty("items").EnumerateArray());

        Assert.Equal("Неизвестный пользователь", entry.GetProperty("userName").GetString());
        Assert.Equal("nobody-here", entry.GetProperty("entity").GetString());
    }

    [Fact]
    public async Task Export_is_csv_for_excel_with_local_time_and_escaped_cells()
    {
        var admin = await factory.SignedInAsync();
        var user = await factory.UserAsync("journal-export");
        await user.CreateWorkspaceAsync("=СУММ(1;2)");

        var response = await admin.GetAsync("/api/journal/export?search=journal-export&offset=-300", Ct);
        Assert.Equal("text/csv", response.Content.Headers.ContentType?.MediaType);

        var bytes = await response.Content.ReadAsByteArrayAsync(Ct);
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);

        var lines = Encoding.UTF8.GetString(bytes[3..]).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("Дата и время;Пользователь;Действие;Объект;Подробности", lines[0]);

        var all = await (await admin.GetAsync("/api/journal/export", Ct)).Content.ReadAsStringAsync(Ct);
        Assert.Contains("\"'=СУММ(1;2)\"", all);
    }
}
