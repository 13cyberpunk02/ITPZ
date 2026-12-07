using System.Net;
using System.Net.Http.Json;
using Itpz.Tests.Infrastructure;

namespace Itpz.Tests.Auth;

public sealed class SettingsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Settings_default_to_document_view_with_autosave_and_persist_per_user()
    {
        var client = await factory.SignedInAsync();

        var settings = (await (await client.GetAsync("/api/session", Ct)).JsonAsync()).GetProperty("settings");
        Assert.Equal("Document", settings.GetProperty("noteView").GetString());
        Assert.True(settings.GetProperty("autoSave").GetBoolean());

        var updated = await client.PutAsJsonAsync("/api/profile/settings", new { noteView = "Steps", autoSave = false }, Ct);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);

        settings = (await (await client.GetAsync("/api/session", Ct)).JsonAsync()).GetProperty("settings");
        Assert.Equal("Steps", settings.GetProperty("noteView").GetString());
        Assert.False(settings.GetProperty("autoSave").GetBoolean());

        var invalid = await client.PutAsJsonAsync("/api/profile/settings", new { noteView = "Spreadsheet", autoSave = true }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }
}
