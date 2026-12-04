using System.Text;
using System.Xml;
using System.Xml.Linq;
using FluentValidation;
using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Audit;
using Itpz.Application.Common.Auth;
using Itpz.Application.Common.Http;
using Itpz.Application.Common.Messaging;
using Itpz.Application.Common.Results;
using Itpz.Application.Common.Schemas;
using Itpz.Application.Common.Validation;
using Itpz.Application.Features.Checks;
using Itpz.Application.Features.Content;
using Itpz.Domain.Entities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Itpz.Application.Features.Workspaces;

/// <summary>Форма импорта: XML-файл записки и данные нового проекта.</summary>
public sealed class ImportWorkspaceForm : IWorkspaceFields
{
    public IFormFile? Note { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? Code { get; set; }

    public string? Comment { get; set; }

    public ProjectType Type { get; set; }

    public bool IsPublic { get; set; }
}

internal sealed class ImportWorkspaceValidator : AbstractValidator<ImportWorkspaceForm>
{
    public const long MaxSize = 20 * 1024 * 1024;

    public ImportWorkspaceValidator()
    {
        Include(new WorkspaceFieldsValidator());
        RuleFor(form => form.Note)
            .NotNull().WithMessage("Выберите XML-файл записки")
            .Must(file => file is { Length: > 0 and <= MaxSize }).When(form => form.Note is not null).WithMessage("Файл пустой или больше 20 МБ")
            .Must(file => file!.FileName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)).When(form => form.Note is not null).WithMessage("Нужен файл .xml");
    }
}

public sealed record ImportWorkspaceCommand(byte[] Xml, string Name, string? Code, string? Comment, ProjectType Type, bool IsPublic);

/// <summary>
/// Новый проект из готовой записки (выгруженной из этой или другой программы). Версия формата - по атрибуту
/// SchemaVersion корневого элемента; записка сразу проверяется, файлы из неё загружаются потом на вкладке «Файлы».
/// </summary>
public sealed class ImportWorkspaceHandler(
    IAppDbContext db,
    ICurrentUser currentUser,
    SchemaCatalog formats,
    CheckRunner checks,
    WorkspaceLoader loader,
    AuditLog audit,
    TimeProvider time) : ICommandHandler<ImportWorkspaceCommand, WorkspaceResponse, Error>
{
    static ImportWorkspaceHandler()
    {
        // Записки встречаются в windows-1251 - кодировка берётся из XML-объявления.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public async Task<Result<WorkspaceResponse, Error>> Handle(ImportWorkspaceCommand command, CancellationToken cancellationToken)
    {
        if (Read(command.Xml).Failed(out var document, out Result<WorkspaceResponse, Error> failure))
        {
            return failure;
        }

        var root = document.Root!;
        if (SchemaCompiler.TryParseVersion(root.Attribute("SchemaVersion")?.Value) is not { } parsed)
        {
            return ValidationFailed.For("note", "В записке не указана версия формата (атрибут SchemaVersion корневого элемента)");
        }

        var (major, minor) = parsed;

        var versionId = await db.SchemaVersions
            .Where(version => version.Major == major && version.Minor == minor)
            .Select(version => (int?)version.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (versionId is not { } formatId)
        {
            return ValidationFailed.For("note", $"Формат записки {major:D2}.{minor:D2} не загружен. Администратор может добавить его в разделе «Форматы записки».");
        }

        var format = await formats.GetAsync(formatId, cancellationToken)
            ?? throw new InvalidOperationException($"Нет версии формата {formatId}");

        if (root.Name.LocalName != format.Root.Name || root.Name.NamespaceName.Length > 0)
        {
            return ValidationFailed.For("note", $"Это не пояснительная записка: корневой элемент «{root.Name.LocalName}», а нужен «{format.Root.Name}»");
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
        project.Note = new NoteDocument { ProjectId = project.Id, Content = NoteXml.Serialize(document), UpdatedAt = now };

        db.Projects.Add(project);
        await checks.RefreshAsync(project, document, format, cancellationToken);
        audit.Write(AuditEventType.ProjectCreated, "Создан проект из XML", project.Name, project.Code);
        await db.SaveChangesAsync(cancellationToken);

        return await loader.LoadAsync(project.Id, cancellationToken);
    }

    private static Result<XDocument, Error> Read(byte[] xml)
    {
        try
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreWhitespace = true };
            using var reader = XmlReader.Create(new MemoryStream(xml), settings);
            var document = XDocument.Load(reader);
            document.Declaration = null;

            return document.Root is null ? ValidationFailed.For("note", "Файл пустой") : document;
        }
        catch (XmlException exception)
        {
            return ValidationFailed.For("note", $"Файл не читается как XML: {exception.Message}");
        }
    }
}

internal sealed class ImportWorkspaceEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapPost("/workspaces/import", async ([FromForm] ImportWorkspaceForm form, ImportWorkspaceHandler handler, CancellationToken cancellationToken) =>
        {
            using var buffer = new MemoryStream();
            await form.Note!.CopyToAsync(buffer, cancellationToken);

            return (await handler.Handle(new ImportWorkspaceCommand(buffer.ToArray(), form.Name, form.Code, form.Comment, form.Type, form.IsPublic), cancellationToken)).ToHttp();
        })
        .Validate<ImportWorkspaceForm>()
        // Форма с файлом: защита от подделки запроса - cookie входа с SameSite=Strict не уходят с чужих сайтов.
        .DisableAntiforgery()
        .RequireAuthorization()
        .WithTags("Проекты")
        .WithSummary("Новый проект из XML-файла записки")
        .WithDescription("multipart/form-data: note - XML записки, name, code, comment, type, isPublic. Версия формата - по атрибуту SchemaVersion.");
}
