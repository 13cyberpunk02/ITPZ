using System.Security.Cryptography;
using Itpz.Application.Common.Abstractions;

namespace Itpz.Infrastructure.Auth;

/// <summary>
/// PBKDF2-HMAC-SHA256, 600 000 итераций (рекомендация OWASP), соль 16 байт.
/// Формат: <c>pbkdf2-sha256$итерации$соль$хэш</c> (base64) - итерации можно поднять, старые хэши останутся рабочими.
/// </summary>
internal sealed class Pbkdf2PasswordHasher : IPasswordHasher
{
    private const string Algorithm = "pbkdf2-sha256";
    private const int Iterations = 600_000;
    private const int SaltSize = 16;
    private const int HashSize = 32;

    /// <summary>Хэш для проверки несуществующего логина - время ответа не выдаёт, есть ли пользователь.</summary>
    private static readonly string DummyHash = Create("dummy-password", RandomNumberGenerator.GetBytes(SaltSize), Iterations);

    public string Hash(string password) => Create(password, RandomNumberGenerator.GetBytes(SaltSize), Iterations);

    public bool Verify(string password, string hash)
    {
        if (!TryParse(hash, out var iterations, out var salt, out var expected))
        {
            TryParse(DummyHash, out iterations, out salt, out expected);
            Derive(password, salt, iterations);

            return false;
        }

        return CryptographicOperations.FixedTimeEquals(Derive(password, salt, iterations), expected);
    }

    private static string Create(string password, byte[] salt, int iterations) =>
        $"{Algorithm}${iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(Derive(password, salt, iterations))}";

    private static byte[] Derive(string password, byte[] salt, int iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, HashSize);

    private static bool TryParse(string hash, out int iterations, out byte[] salt, out byte[] expected)
    {
        iterations = 0;
        salt = expected = [];
        var parts = hash.Split('$');

        if (parts is not [Algorithm, var count, var saltText, var hashText] || !int.TryParse(count, out iterations))
        {
            return false;
        }

        try
        {
            salt = Convert.FromBase64String(saltText);
            expected = Convert.FromBase64String(hashText);

            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
