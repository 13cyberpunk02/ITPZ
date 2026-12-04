using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Itpz.Tests.Infrastructure;

internal static class Http
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public static async Task<HttpResponseMessage> LoginAsync(this HttpClient client, string login, string password) =>
        await client.PostAsJsonAsync("/api/auth/login", new { login, password }, Json, TestContext.Current.CancellationToken);

    public static async Task<HttpClient> SignedInAsync(this ApiFactory factory, string login = ApiFactory.AdminLogin, string password = ApiFactory.AdminPassword)
    {
        var client = factory.Browser();
        var response = await client.LoginAsync(login, password);
        response.EnsureSuccessStatusCode();

        return client;
    }

    public static async Task<JsonElement> JsonAsync(this HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(Json, TestContext.Current.CancellationToken);

    /// <summary>Значение cookie из заголовков Set-Cookie ответа.</summary>
    public static string? SetCookie(this HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.FirstOrDefault(value => value.StartsWith(name + "=", StringComparison.Ordinal))
            : null;

    public static string? CookieValue(this HttpResponseMessage response, string name) =>
        response.SetCookie(name)?.Split(';')[0][(name.Length + 1)..];

    public static async Task<HttpResponseMessage> PostWithCookieAsync(this HttpClient client, string url, string cookie)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Add("Cookie", cookie);

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }
}
