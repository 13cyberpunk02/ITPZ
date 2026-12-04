using System.Net.Http.Json;
using System.Text.Json;
using Itpz.Tests.Infrastructure;

namespace Itpz.Tests.Workspaces;

internal static class WorkspaceFixture
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static async Task<int> FormatIdAsync(this HttpClient client, string version = "01.07")
    {
        var formats = await (await client.GetAsync("/api/formats", Ct)).JsonAsync();

        return formats.EnumerateArray().First(format => format.GetProperty("version").GetString() == version).GetProperty("id").GetInt32();
    }

    public static async Task<JsonElement> CreateWorkspaceAsync(this HttpClient client, string name = "Котельная", bool isPublic = false)
    {
        var response = await client.PostAsJsonAsync("/api/workspaces", new
        {
            name,
            code = "ИТ-01",
            type = "IndustrialObject",
            formatId = await client.FormatIdAsync(),
            isPublic,
        }, Http.Json, Ct);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));

        return await response.JsonAsync();
    }

    /// <summary>Пользователь с логином login и паролем Pass12345 (создаётся администратором, если его ещё нет).</summary>
    public static async Task<HttpClient> UserAsync(this ApiFactory factory, string login)
    {
        var admin = await factory.SignedInAsync();
        await admin.PostAsJsonAsync("/api/members", new { login, password = "Pass12345", lastName = "Петров", firstName = login }, Http.Json, Ct);

        return await factory.SignedInAsync(login, "Pass12345");
    }
}
