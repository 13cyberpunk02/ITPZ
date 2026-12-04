using System.Security.Cryptography;
using System.Text;

namespace Itpz.Application.Features.Auth;

/// <summary>Токены обновления: случайные 256 бит, в базе - только SHA-256.</summary>
public static class RefreshTokens
{
    public static string Generate() => Base64UrlEncode(RandomNumberGenerator.GetBytes(32));

    public static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
