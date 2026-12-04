using FluentValidation;

namespace Itpz.Application.Common.Validation;

/// <summary>Общие правила полей.</summary>
public static class Rules
{
    public static IRuleBuilderOptions<T, string> Login<T>(this IRuleBuilder<T, string> rule) => rule
        .NotEmpty()
        .Length(3, 64)
        .Matches("^[A-Za-z0-9._-]+$").WithMessage("Логин может содержать только латинские буквы, цифры и знаки . _ -");

    public static IRuleBuilderOptions<T, string> Password<T>(this IRuleBuilder<T, string> rule) => rule
        .NotEmpty()
        .Length(8, 128)
        .Matches(@"\p{L}").WithMessage("Пароль должен содержать хотя бы одну букву")
        .Matches(@"\d").WithMessage("Пароль должен содержать хотя бы одну цифру");

    public static IRuleBuilderOptions<T, string> PersonName<T>(this IRuleBuilder<T, string> rule) => rule
        .NotEmpty()
        .MaximumLength(100);
}
