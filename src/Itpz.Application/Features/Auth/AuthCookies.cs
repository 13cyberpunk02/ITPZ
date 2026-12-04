using Microsoft.AspNetCore.Http;
using Itpz.Application.Common.Auth;

namespace Itpz.Application.Features.Auth;

/// <summary>
/// Cookie сессии: HttpOnly (недоступны JavaScript), SameSite=Strict (не уходят с чужих сайтов).
/// Токен обновления отправляется браузером только на /api/session.
/// </summary>
public static class AuthCookies
{
    public const string Access = "itpz_access";
    public const string Refresh = "itpz_refresh";

    private const string AccessPath = "/api";
    private const string RefreshPath = "/api/session";

    public static void Write(HttpResponse response, AuthSession session, AuthOptions options)
    {
        response.Cookies.Append(Access, session.AccessToken, Options(AccessPath, session.AccessTokenExpiresAt, options));
        response.Cookies.Append(Refresh, session.RefreshToken, Options(RefreshPath, session.RefreshTokenExpiresAt, options));
    }

    public static void Clear(HttpResponse response, AuthOptions options)
    {
        response.Cookies.Delete(Access, Options(AccessPath, null, options));
        response.Cookies.Delete(Refresh, Options(RefreshPath, null, options));
    }

    public static string? ReadRefresh(HttpRequest request) => request.Cookies[Refresh];

    private static CookieOptions Options(string path, DateTimeOffset? expires, AuthOptions options) => new()
    {
        HttpOnly = true,
        Secure = options.SecureCookies,
        SameSite = SameSiteMode.Strict,
        Path = path,
        Expires = expires,
        IsEssential = true,
    };
}
