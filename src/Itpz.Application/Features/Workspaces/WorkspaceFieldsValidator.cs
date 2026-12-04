using FluentValidation;
using Itpz.Domain.Entities;

namespace Itpz.Application.Features.Workspaces;

public interface IWorkspaceFields
{
    string Name { get; }

    string? Code { get; }

    string? Comment { get; }

    ProjectType Type { get; }
}

internal sealed class WorkspaceFieldsValidator : AbstractValidator<IWorkspaceFields>
{
    public WorkspaceFieldsValidator()
    {
        RuleFor(request => request.Name).NotEmpty().MaximumLength(500).WithName("Наименование");
        RuleFor(request => request.Code).MaximumLength(100).WithName("Шифр");
        RuleFor(request => request.Comment).MaximumLength(2000).WithName("Комментарий");
        RuleFor(request => request.Type).IsInEnum().WithName("Вид объекта");
    }

    public static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
