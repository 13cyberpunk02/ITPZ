using FluentValidation;

namespace Itpz.Application.Common.Auth;

/// <summary>Настройки входа (раздел «Auth» конфигурации).</summary>
public sealed class AuthOptions
{
    public const string Section = "Auth";

    public string Issuer { get; set; } = "itpz";

    public string Audience { get; set; } = "itpz";

    /// <summary>Ключ подписи JWT, не короче 32 символов. Задаётся переменной окружения Auth__SigningKey.</summary>
    public string SigningKey { get; set; } = string.Empty;

    public TimeSpan AccessTokenLifetime { get; set; } = TimeSpan.FromMinutes(15);

    public TimeSpan RefreshTokenLifetime { get; set; } = TimeSpan.FromDays(14);

    /// <summary>
    /// Флаг Secure у cookie. Выключать только если система открывается по http не с localhost
    /// (браузер не сохранит Secure-cookie по http).
    /// </summary>
    public bool SecureCookies { get; set; } = true;

    /// <summary>Попыток входа в минуту с одного IP-адреса.</summary>
    public int LoginAttemptsPerMinute { get; set; } = 10;
}

internal sealed class AuthOptionsValidator : AbstractValidator<AuthOptions>
{
    public AuthOptionsValidator()
    {
        RuleFor(options => options.SigningKey)
            .NotEmpty().WithMessage("Не задан Auth:SigningKey (ключ подписи JWT).")
            .MinimumLength(32).WithMessage("Auth:SigningKey должен быть не короче 32 символов.");
        RuleFor(options => options.Issuer).NotEmpty();
        RuleFor(options => options.Audience).NotEmpty();
        RuleFor(options => options.AccessTokenLifetime).InclusiveBetween(TimeSpan.FromMinutes(1), TimeSpan.FromHours(2));
        RuleFor(options => options.LoginAttemptsPerMinute).InclusiveBetween(1, 10_000);
        RuleFor(options => options.RefreshTokenLifetime).InclusiveBetween(TimeSpan.FromHours(1), TimeSpan.FromDays(90));
    }
}
