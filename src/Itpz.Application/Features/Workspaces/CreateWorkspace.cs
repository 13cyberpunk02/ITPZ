using FluentValidation;
using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Audit;
using Itpz.Application.Common.Auth;
using Itpz.Application.Common.Http;
using Itpz.Application.Common.Messaging;
using Itpz.Application.Common.Results;
using Itpz.Application.Common.Validation;
using Itpz.Domain.Entities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Itpz.Application.Features.Workspaces;

/// <param name="FormatId">Версия формата записки; не нужна, если проект создаётся из шаблона.</param>
/// <param name="TemplateId">Шаблон: записка копируется из него, формат - тот же.</param>
public sealed record CreateWorkspaceRequest(
    string Name,
    string? Code,
    string? Comment,
    ProjectType Type,
    int? FormatId = null,
    Guid? TemplateId = null,
    bool IsPublic = false) : IWorkspaceFields;

internal sealed class CreateWorkspaceValidator : AbstractValidator<CreateWorkspaceRequest>
{
    public CreateWorkspaceValidator()
    {
        Include(new WorkspaceFieldsValidator());
        RuleFor(request => request.FormatId)
            .NotNull().When(request => request.TemplateId is null).WithMessage("Выберите версию формата записки или шаблон");
    }
}

public sealed class CreateWorkspaceHandler(
    IAppDbContext db,
    ICurrentUser currentUser,
    WorkspaceAccess access,
    WorkspaceLoader loader,
    AuditLog audit,
    TimeProvider time) : ICommandHandler<CreateWorkspaceRequest, WorkspaceResponse, Error>
{
    public async Task<Result<WorkspaceResponse, Error>> Handle(CreateWorkspaceRequest command, CancellationToken cancellationToken)
    {
        int formatId;
        string content;

        if (command.TemplateId is { } templateId)
        {
            var template = await access.Visible()
                .Where(project => project.Id == templateId && project.Status == ProjectStatus.Template && project.DeletedAt == null)
                .Select(project => new { project.SchemaVersionId, project.Note.Content })
                .FirstOrDefaultAsync(cancellationToken);

            if (template is null)
            {
                return WorkspaceErrors.TemplateNotFound;
            }

            (formatId, content) = (template.SchemaVersionId, template.Content);
        }
        else
        {
            var format = await db.SchemaVersions
                .Where(version => version.Id == command.FormatId)
                .Select(version => new { version.Id, version.Major, version.Minor, version.IsActive })
                .FirstOrDefaultAsync(cancellationToken);

            if (format is not { IsActive: true })
            {
                return ValidationFailed.For("formatId", "Версия формата не найдена или выключена");
            }

            formatId = format.Id;
            content = NoteXmlTemplate.Empty($"{format.Major:D2}.{format.Minor:D2}");
        }

        var now = time.GetUtcNow();
        var project = new Project
        {
            Name = command.Name.Trim(),
            Code = WorkspaceFieldsValidator.Clean(command.Code),
            Comment = WorkspaceFieldsValidator.Clean(command.Comment),
            Type = command.Type,
            IsPublic = command.IsPublic,
            OwnerId = currentUser.Id,
            SchemaVersionId = formatId,
            CreatedAt = now,
            UpdatedAt = now,
        };
        project.Note = new NoteDocument { ProjectId = project.Id, Content = content, UpdatedAt = now };

        db.Projects.Add(project);
        audit.Write(AuditEventType.ProjectCreated, "Создан проект", project.Name, project.Code);
        await db.SaveChangesAsync(cancellationToken);

        return await loader.LoadAsync(project.Id, cancellationToken);
    }
}

/// <summary>Пустая записка: только корневой элемент с номером версии формата.</summary>
public static class NoteXmlTemplate
{
    public static string Empty(string version) =>
        $"""<?xml version="1.0" encoding="utf-8"?><ExplanatoryNote SchemaVersion="{version}" />""";
}

internal sealed class CreateWorkspaceEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapPost("/workspaces", (CreateWorkspaceRequest request, CreateWorkspaceHandler handler, CancellationToken cancellationToken) =>
            handler.Handle(request, cancellationToken).ToHttp())
        .Validate<CreateWorkspaceRequest>()
        .RequireAuthorization()
        .WithTags("Проекты")
        .WithSummary("Создание проекта")
        .WithDescription("Новая пустая записка выбранной версии формата или копия записки шаблона.");
}
