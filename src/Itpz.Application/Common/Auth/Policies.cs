namespace Itpz.Application.Common.Auth;

public static class Policies
{
    /// <summary>Только администратор.</summary>
    public const string Admin = "admin";

    /// <summary>Ограничение частоты попыток входа.</summary>
    public const string LoginRateLimit = "login";
}
