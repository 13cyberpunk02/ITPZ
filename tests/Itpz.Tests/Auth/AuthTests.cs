using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Itpz.Domain.Entities;
using Itpz.Infrastructure.Persistence;
using Itpz.Tests.Infrastructure;

namespace Itpz.Tests.Auth;

public sealed class AuthTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Login_sets_http_only_cookies_and_returns_user()
    {
        var client = factory.Browser();

        var response = await client.LoginAsync("ADMIN", ApiFactory.AdminPassword);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var user = await response.JsonAsync();
        Assert.Equal("admin", user.GetProperty("login").GetString());
        Assert.Equal("Admin", user.GetProperty("role").GetString());

        var access = response.SetCookie("itpz_access");
        var refresh = response.SetCookie("itpz_refresh");
        Assert.NotNull(access);
        Assert.NotNull(refresh);
        Assert.Contains("httponly", access, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", access, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", access, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/api/session", refresh, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("token", await response.Content.ReadAsStringAsync(Ct), StringComparison.OrdinalIgnoreCase);

        var me = await client.GetAsync("/api/session", Ct);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }

    [Fact]
    public async Task Wrong_password_returns_401_with_readable_message()
    {
        var response = await factory.Browser().LoginAsync(ApiFactory.AdminLogin, "wrong-password-1");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Неверный логин или пароль", (await response.JsonAsync()).GetProperty("detail").GetString());
        Assert.Null(response.SetCookie("itpz_access"));
    }

    [Fact]
    public async Task Empty_login_returns_field_errors()
    {
        var response = await factory.Browser().LoginAsync("", "");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = (await response.JsonAsync()).GetProperty("errors");
        Assert.Contains("Логин", errors.GetProperty("login")[0].GetString());
        Assert.True(errors.TryGetProperty("password", out _));
    }

    [Fact]
    public async Task Malformed_json_is_reported_readably()
    {
        using var content = new StringContent("{\"login\": 42, \"password\": \"x\"}", System.Text.Encoding.UTF8, "application/json");

        var response = await factory.Raw().PostAsync("/api/session", content, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.JsonAsync();
        Assert.Equal("Проверьте введённые данные", problem.GetProperty("title").GetString());
        Assert.Equal("Неверный формат значения", problem.GetProperty("errors").GetProperty("login")[0].GetString());
    }

    [Fact]
    public async Task Api_requires_cookie_and_ignores_authorization_header()
    {
        var signedIn = await factory.Browser().LoginAsync(ApiFactory.AdminLogin, ApiFactory.AdminPassword);
        var token = signedIn.CookieValue("itpz_access");
        var client = factory.Raw();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/session", Ct)).StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/session", Ct)).StatusCode);
    }

    [Fact]
    public async Task Refresh_rotates_token_and_reuse_after_window_revokes_all_sessions()
    {
        var login = await factory.Browser().LoginAsync(ApiFactory.AdminLogin, ApiFactory.AdminPassword);
        var first = "itpz_refresh=" + login.CookieValue("itpz_refresh");
        var client = factory.Raw();

        var rotated = await client.PostWithCookieAsync("/api/session/renew", first);
        Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);
        var second = "itpz_refresh=" + rotated.CookieValue("itpz_refresh");
        Assert.NotEqual(first, second);

        // Вторая вкладка обновилась тем же токеном почти одновременно - это не кража.
        Assert.Equal(HttpStatusCode.OK, (await client.PostWithCookieAsync("/api/session/renew", first)).StatusCode);

        // Через минуту старый токен - признак кражи: отзываются все сессии, включая новую.
        factory.Time.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostWithCookieAsync("/api/session/renew", first)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostWithCookieAsync("/api/session/renew", second)).StatusCode);
    }

    [Fact]
    public async Task Logout_revokes_refresh_token()
    {
        var client = await factory.SignedInAsync();

        var logout = await client.DeleteAsync("/api/session", Ct);

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync("/api/session/renew", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/session", Ct)).StatusCode);
    }

    [Fact]
    public async Task Change_password_checks_current_and_keeps_session()
    {
        var admin = await factory.SignedInAsync();
        await admin.PostAsJsonAsync("/api/members", new { login = "changer", password = "Start12345", lastName = "Иванов", firstName = "Иван" }, Http.Json, Ct);
        var client = await factory.SignedInAsync("changer", "Start12345");

        var wrong = await client.PutAsJsonAsync("/api/profile/password", new { currentPassword = "Wrong12345", newPassword = "Next12345" }, Http.Json, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        Assert.True((await wrong.JsonAsync()).GetProperty("errors").TryGetProperty("currentPassword", out _));

        var changed = await client.PutAsJsonAsync("/api/profile/password", new { currentPassword = "Start12345", newPassword = "Next12345" }, Http.Json, Ct);
        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/session", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.Browser().LoginAsync("changer", "Start12345")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await factory.Browser().LoginAsync("changer", "Next12345")).StatusCode);
    }

    [Fact]
    public async Task Login_is_written_to_audit_log()
    {
        await factory.SignedInAsync();

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.True(await db.AuditEvents.AnyAsync(e => e.Type == AuditEventType.Login && e.Entity == ApiFactory.AdminLogin, Ct));
    }
}
