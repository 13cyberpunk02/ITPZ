using System.Net;
using System.Net.Http.Json;
using Itpz.Tests.Infrastructure;

namespace Itpz.Tests.Users;

public sealed class UserTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private CancellationToken Ct => TestContext.Current.CancellationToken;

    private static object NewUser(string login, string password = "Pass12345", string role = "User") =>
        new { login, password, lastName = "Петров", firstName = "Пётр", middleName = "Петрович", email = $"{login}@example.com", phone = "+7 (900) 000-00-00", role };

    [Fact]
    public async Task Admin_creates_lists_and_updates_user()
    {
        var admin = await factory.SignedInAsync();

        var created = await admin.PostAsJsonAsync("/api/members", NewUser("Petrov"), Http.Json, Ct);
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var user = await created.JsonAsync();
        Assert.Equal("petrov", user.GetProperty("login").GetString());
        Assert.Equal("Петров Пётр Петрович", user.GetProperty("fullName").GetString());
        var id = user.GetProperty("id").GetGuid();

        var list = await (await admin.GetAsync("/api/members?search=петров", Ct)).JsonAsync();
        Assert.Contains(list.GetProperty("items").EnumerateArray(), item => item.GetProperty("id").GetGuid() == id);

        var updated = await admin.PutAsJsonAsync($"/api/members/{id}", new { lastName = "Петров", firstName = "Павел", middleName = (string?)null, email = "", phone = "", role = "Admin" }, Http.Json, Ct);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var body = await updated.JsonAsync();
        Assert.Equal("Admin", body.GetProperty("role").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, body.GetProperty("email").ValueKind);
    }

    [Fact]
    public async Task Duplicate_login_is_conflict()
    {
        var admin = await factory.SignedInAsync();
        await admin.PostAsJsonAsync("/api/members", NewUser("twin"), Http.Json, Ct);

        var duplicate = await admin.PostAsJsonAsync("/api/members", NewUser("TWIN"), Http.Json, Ct);

        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal("Логин «twin» уже занят", (await duplicate.JsonAsync()).GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Invalid_fields_are_reported_in_russian()
    {
        var admin = await factory.SignedInAsync();

        var response = await admin.PostAsJsonAsync("/api/members", new { login = "ab", password = "short", lastName = "", firstName = "Имя", email = "not-mail", role = "User" }, Http.Json, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = (await response.JsonAsync()).GetProperty("errors");
        Assert.Contains("Логин", errors.GetProperty("login")[0].GetString());
        Assert.Contains(errors.GetProperty("password").EnumerateArray(), message => message.GetString()!.Contains("цифру"));
        Assert.Contains("Фамилия", errors.GetProperty("lastName")[0].GetString());
        Assert.True(errors.TryGetProperty("email", out _));
    }

    [Fact]
    public async Task Regular_user_cannot_manage_users()
    {
        var admin = await factory.SignedInAsync();
        await admin.PostAsJsonAsync("/api/members", NewUser("regular"), Http.Json, Ct);
        var user = await factory.SignedInAsync("regular", "Pass12345");

        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync("/api/members", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.Raw().GetAsync("/api/members", Ct)).StatusCode);
    }

    [Fact]
    public async Task Blocking_user_ends_sessions_and_prevents_login()
    {
        var admin = await factory.SignedInAsync();
        var id = (await (await admin.PostAsJsonAsync("/api/members", NewUser("blocked"), Http.Json, Ct)).JsonAsync()).GetProperty("id").GetGuid();
        var user = await factory.SignedInAsync("blocked", "Pass12345");

        var blocked = await admin.PutAsJsonAsync($"/api/members/{id}/active", new { isActive = false }, Http.Json, Ct);

        Assert.Equal(HttpStatusCode.OK, blocked.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await user.PostAsync("/api/session/renew", null, Ct)).StatusCode);
        var login = await factory.Browser().LoginAsync("blocked", "Pass12345");
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
        Assert.Contains("заблокирована", (await login.JsonAsync()).GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Admin_cannot_block_or_demote_self()
    {
        var admin = await factory.SignedInAsync();
        var me = await (await admin.GetAsync("/api/session", Ct)).JsonAsync();
        var id = me.GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"/api/members/{id}/active", new { isActive = false }, Http.Json, Ct)).StatusCode);
        var demote = await admin.PutAsJsonAsync($"/api/members/{id}", new { lastName = "Администратор", firstName = "Системный", role = "User" }, Http.Json, Ct);
        Assert.Equal(HttpStatusCode.Conflict, demote.StatusCode);
    }

    [Fact]
    public async Task Unknown_user_is_404()
    {
        var admin = await factory.SignedInAsync();

        var response = await admin.GetAsync($"/api/members/{Guid.NewGuid()}", Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("Пользователь не найден", (await response.JsonAsync()).GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Scalar_documentation_lists_endpoints()
    {
        var document = await factory.Raw().GetStringAsync("/openapi/v1.json", Ct);

        Assert.Contains("/api/session", document);
        Assert.Contains("/api/members/{id}", document);
        Assert.Contains("\"409\"", document);
    }
}
