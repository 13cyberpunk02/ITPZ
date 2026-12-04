using FluentValidation;
using Itpz.Application.Common.Validation;
using Itpz.Domain.Entities;

namespace Itpz.Application.Features.Users;

/// <summary>Поля карточки пользователя - общие для создания и правки.</summary>
public interface IUserFields
{
    string LastName { get; }

    string FirstName { get; }

    string? MiddleName { get; }

    string? Email { get; }

    string? Phone { get; }

    UserRole Role { get; }
}

internal sealed class UserFieldsValidator : AbstractValidator<IUserFields>
{
    public UserFieldsValidator()
    {
        RuleFor(fields => fields.LastName).PersonName().WithName("Фамилия");
        RuleFor(fields => fields.FirstName).PersonName().WithName("Имя");
        RuleFor(fields => fields.MiddleName).MaximumLength(100).WithName("Отчество");
        RuleFor(fields => fields.Email).MaximumLength(256).EmailAddress().WithName("E-mail")
            .When(fields => !string.IsNullOrWhiteSpace(fields.Email));
        RuleFor(fields => fields.Phone).MaximumLength(32).WithName("Телефон")
            .Matches(@"^[+\d\s()-]*$").WithMessage("Телефон может содержать только цифры, пробелы и знаки + ( ) -");
        RuleFor(fields => fields.Role).IsInEnum().WithName("Роль");
    }

    public static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
