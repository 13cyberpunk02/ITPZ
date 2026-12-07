using System.Text;
using System.Text.Json;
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
using Itpz.Application.Features.Workspaces;
using Itpz.Domain.Entities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Itpz.Application.Features.Upgrades;

/// <param name="ErrorsBefore">Ошибок проверки сейчас.</param>
/// <param name="ErrorsAfter">Ошибок проверки после перевода (без сверки с файлами).</param>
public sealed record UpgradePreview(
    WorkspaceFormat From,
    WorkspaceFormat To,
    int Moved,
    IReadOnlyList<LostValue> Lost,
    IReadOnlyList<string> Renamed,
    int ErrorsBefore,
    int ErrorsAfter);

/// <summary>Отметка о последнем переводе: с какой версии, когда и что не перенеслось.</summary>
public sealed record UpgradeBackupResponse(WorkspaceFormat From, DateTimeOffset CreatedAt, int Moved, IReadOnlyList<LostValue> Lost);

public sealed record UpgradeRequest(int FormatId);

internal sealed class UpgradeRequestValidator : AbstractValidator<UpgradeRequest>
{
    public UpgradeRequestValidator() => RuleFor(request => request.FormatId).GreaterThan(0).WithName("Версия формата");
}

internal static class UpgradeErrors
{
    public static readonly NotFound FormatNotFound = new("Версия формата не найдена или выключена");

    public static readonly Conflict SameFormat = new("Проект уже на этой версии формата");

    public static readonly NotFound NoBackup = new("Проект не переводился на другую версию или отметка о переводе снята");
}

/// <summary>
/// Перевод проекта на другую версию формата. Сначала - предварительный просмотр (ничего не меняет),
/// затем перевод: прежняя записка сохраняется, и проект можно вернуть на прежнюю версию.
/// </summary>
public sealed class UpgradeService(
    IAppDbContext db,
    WorkspaceAccess access,
    ICurrentUser currentUser,
    SchemaCatalog formats,
    CheckRunner checks,
    WorkspaceLoader loader,
    AuditLog audit,
    TimeProvider time)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<Result<UpgradePreview, Error>> PreviewAsync(Guid id, int formatId, CancellationToken cancellationToken)
    {
        if ((await access.FindAsync(id, WorkspaceAccessLevel.Edit, cancellationToken, withNote: true)).Failed(out var project, out Result<UpgradePreview, Error> failure))
        {
            return failure;
        }

        if ((await PrepareAsync(project, formatId, cancellationToken)).Failed(out var plan, out failure))
        {
            return failure;
        }

        var before = await db.ValidationErrors.CountAsync(error => error.ProjectId == project.Id, cancellationToken);
        var after = NoteChecker.Check(plan.Conversion.Document, plan.To).Count;

        return new UpgradePreview(plan.FromFormat, plan.ToFormat, plan.Conversion.Moved, plan.Conversion.Lost, plan.Conversion.Renamed, before, after);
    }

    public async Task<Result<WorkspaceResponse, Error>> ApplyAsync(Guid id, int formatId, CancellationToken cancellationToken)
    {
        if ((await access.FindAsync(id, WorkspaceAccessLevel.Edit, cancellationToken, withNote: true)).Failed(out var project, out Result<WorkspaceResponse, Error> failure))
        {
            return failure;
        }

        if ((await PrepareAsync(project, formatId, cancellationToken)).Failed(out var plan, out failure))
        {
            return failure;
        }

        var now = time.GetUtcNow();
        await db.NoteBackups.Where(backup => backup.ProjectId == project.Id).ExecuteDeleteAsync(cancellationToken);
        db.NoteBackups.Add(new NoteBackup
        {
            ProjectId = project.Id,
            SchemaVersionId = project.SchemaVersionId,
            Content = project.Note.Content,
            Lost = JsonSerializer.Serialize(plan.Conversion.Lost, Json),
            Moved = plan.Conversion.Moved,
            CreatedAt = now,
            CreatedById = currentUser.Id,
        });

        project.SchemaVersionId = formatId;
        project.Note.Content = NoteXml.Serialize(plan.Conversion.Document);
        project.Note.UpdatedAt = now;
        project.UpdatedAt = now;

        await checks.RefreshAsync(project, plan.Conversion.Document, plan.To, cancellationToken);
        audit.Write(
            AuditEventType.ProjectChanged,
            $"Проект переведён на формат {plan.ToFormat.Version}",
            project.Name,
            $"с {plan.FromFormat.Version}; перенесено значений: {plan.Conversion.Moved}, не перенесено: {plan.Conversion.Lost.Count}");

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ContentErrors.TooBusy;
        }

        return await loader.LoadAsync(project.Id, cancellationToken);
    }

    public async Task<Result<UpgradeBackupResponse, Error>> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        if ((await access.FindAsync(id, WorkspaceAccessLevel.Read, cancellationToken)).Failed(out var project, out Result<UpgradeBackupResponse, Error> failure))
        {
            return failure;
        }

        var backup = await db.NoteBackups
            .Where(candidate => candidate.ProjectId == project.Id)
            .Select(candidate => new { candidate.SchemaVersionId, candidate.SchemaVersion.Major, candidate.SchemaVersion.Minor, candidate.CreatedAt, candidate.Moved, candidate.Lost })
            .FirstOrDefaultAsync(cancellationToken);

        if (backup is null)
        {
            return UpgradeErrors.NoBackup;
        }

        return new UpgradeBackupResponse(
            new WorkspaceFormat(backup.SchemaVersionId, $"{backup.Major:D2}.{backup.Minor:D2}"),
            backup.CreatedAt,
            backup.Moved,
            JsonSerializer.Deserialize<List<LostValue>>(backup.Lost, Json) ?? []);
    }

    public async Task<Result<FileDownload, Error>> DownloadAsync(Guid id, CancellationToken cancellationToken)
    {
        if ((await access.FindAsync(id, WorkspaceAccessLevel.Read, cancellationToken)).Failed(out var project, out Result<FileDownload, Error> failure))
        {
            return failure;
        }

        var backup = await db.NoteBackups
            .Where(candidate => candidate.ProjectId == project.Id)
            .Select(candidate => new { candidate.Content, candidate.SchemaVersion.Major, candidate.SchemaVersion.Minor })
            .FirstOrDefaultAsync(cancellationToken);

        if (backup is null)
        {
            return UpgradeErrors.NoBackup;
        }

        var name = string.Concat((project.Code ?? project.Name).Select(symbol => Path.GetInvalidFileNameChars().Contains(symbol) ? '_' : symbol)).Trim();

        return new FileDownload($"{name} ({backup.Major:D2}.{backup.Minor:D2}).xml", "application/xml", Encoding.UTF8.GetBytes(NoteXml.Serialize(NoteXml.Parse(backup.Content))));
    }

    /// <summary>Вернуть проект на прежнюю версию: записка - как была до перевода (правки после перевода не сохраняются).</summary>
    public async Task<Result<WorkspaceResponse, Error>> RevertAsync(Guid id, CancellationToken cancellationToken)
    {
        if ((await access.FindAsync(id, WorkspaceAccessLevel.Edit, cancellationToken, withNote: true)).Failed(out var project, out Result<WorkspaceResponse, Error> failure))
        {
            return failure;
        }

        if (await db.NoteBackups.Include(backup => backup.SchemaVersion).FirstOrDefaultAsync(backup => backup.ProjectId == project.Id, cancellationToken) is not { } backup)
        {
            return UpgradeErrors.NoBackup;
        }

        var format = await formats.GetAsync(backup.SchemaVersionId, cancellationToken)
            ?? throw new InvalidOperationException($"Нет версии формата {backup.SchemaVersionId}");

        var now = time.GetUtcNow();
        var document = NoteXml.Parse(backup.Content);
        project.SchemaVersionId = backup.SchemaVersionId;
        project.Note.Content = backup.Content;
        project.Note.UpdatedAt = now;
        project.UpdatedAt = now;
        db.NoteBackups.Remove(backup);

        await checks.RefreshAsync(project, document, format, cancellationToken);
        audit.Write(AuditEventType.ProjectChanged, $"Проект возвращён на формат {backup.SchemaVersion.Name}", project.Name);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ContentErrors.TooBusy;
        }

        return await loader.LoadAsync(project.Id, cancellationToken);
    }

    /// <summary>Снять отметку о переводе: прежняя записка удаляется, вернуть прежнюю версию будет нельзя.</summary>
    public async Task<Result<Success, Error>> DismissAsync(Guid id, CancellationToken cancellationToken)
    {
        if ((await access.FindAsync(id, WorkspaceAccessLevel.Manage, cancellationToken)).Failed(out var project, out Result<Success, Error> failure))
        {
            return failure;
        }

        await db.NoteBackups.Where(backup => backup.ProjectId == project.Id).ExecuteDeleteAsync(cancellationToken);

        return Result.Success;
    }

    private sealed record Plan(SchemaModel To, WorkspaceFormat FromFormat, WorkspaceFormat ToFormat, Conversion Conversion);

    private async Task<Result<Plan, Error>> PrepareAsync(Project project, int formatId, CancellationToken cancellationToken)
    {
        if (formatId == project.SchemaVersionId)
        {
            return UpgradeErrors.SameFormat;
        }

        var versions = await db.SchemaVersions
            .Where(version => version.Id == formatId || version.Id == project.SchemaVersionId)
            .Select(version => new { version.Id, version.Major, version.Minor, version.IsActive })
            .ToListAsync(cancellationToken);

        if (versions.FirstOrDefault(version => version.Id == formatId) is not { IsActive: true } target)
        {
            return UpgradeErrors.FormatNotFound;
        }

        var current = versions.Single(version => version.Id == project.SchemaVersionId);
        var from = await formats.GetAsync(project.SchemaVersionId, cancellationToken) ?? throw new InvalidOperationException($"Нет версии формата {project.SchemaVersionId}");
        var to = await formats.GetAsync(formatId, cancellationToken) ?? throw new InvalidOperationException($"Нет версии формата {formatId}");

        return new Plan(
            to,
            new WorkspaceFormat(current.Id, $"{current.Major:D2}.{current.Minor:D2}"),
            new WorkspaceFormat(target.Id, $"{target.Major:D2}.{target.Minor:D2}"),
            NoteConverter.Convert(NoteXml.Parse(project.Note.Content), from, to));
    }
}

internal sealed class UpgradeEndpoints : IEndpoint
{
    public void Map(IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/workspaces/{id:guid}/upgrade").RequireAuthorization().WithTags("Проекты");

        group.MapGet("/preview", (Guid id, int formatId, UpgradeService service, CancellationToken cancellationToken) =>
                service.PreviewAsync(id, formatId, cancellationToken).ToHttp())
            .WithSummary("Что будет при переводе на другую версию формата")
            .WithDescription("Ничего не меняет: сколько значений перенесётся, какие нет, сколько ошибок проверки будет после перевода.");

        group.MapPost("", (Guid id, UpgradeRequest request, UpgradeService service, CancellationToken cancellationToken) =>
                service.ApplyAsync(id, request.FormatId, cancellationToken).ToHttp())
            .Validate<UpgradeRequest>()
            .WithSummary("Перевести проект на другую версию формата")
            .WithDescription("Прежняя записка сохраняется: её можно скачать, а проект - вернуть на прежнюю версию.");

        group.MapGet("", (Guid id, UpgradeService service, CancellationToken cancellationToken) =>
                service.GetAsync(id, cancellationToken).ToHttp())
            .WithSummary("Отметка о последнем переводе")
            .WithDescription("С какой версии переведён проект и какие значения не перенеслись. 404 - не переводился.");

        group.MapGet("/note", (Guid id, UpgradeService service, CancellationToken cancellationToken) =>
                service.DownloadAsync(id, cancellationToken).ToFile())
            .WithSummary("Скачать записку до перевода");

        group.MapPost("/revert", (Guid id, UpgradeService service, CancellationToken cancellationToken) =>
                service.RevertAsync(id, cancellationToken).ToHttp())
            .WithSummary("Вернуть проект на прежнюю версию формата")
            .WithDescription("Записка - как была до перевода; правки, сделанные после перевода, не сохраняются.");

        group.MapDelete("", (Guid id, UpgradeService service, CancellationToken cancellationToken) =>
                service.DismissAsync(id, cancellationToken).ToHttp())
            .WithSummary("Снять отметку о переводе")
            .WithDescription("Прежняя записка удаляется, вернуть прежнюю версию будет нельзя.");
    }
}
