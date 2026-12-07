using Itpz.Application.Common.Schemas;
using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Audit;
using Itpz.Application.Common.Auth;
using Itpz.Application.Common.Http;
using Itpz.Application.Common.Messaging;
using Itpz.Application.Common.Results;
using Itpz.Domain.Entities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Itpz.Application.Features.Schemas;

public sealed record UploadSchemaVersionCommand(string Xsd, string Xsl);

/// <summary>Загрузка новой версии схемы. Номер версии берётся из XSD (атрибут SchemaVersion корневого элемента).</summary>
public sealed class UploadSchemaVersionHandler(
    IAppDbContext db,
    SchemaVersionImporter importer,
    AuditLog audit,
    SchemaCatalog schemas,
    ILogger<UploadSchemaVersionHandler> logger) : ICommandHandler<UploadSchemaVersionCommand, SchemaVersionResponse, Conflict>
{
    public async Task<Result<SchemaVersionResponse, Conflict>> Handle(UploadSchemaVersionCommand command, CancellationToken cancellationToken)
    {
        var created = importer.Create(command.Xsd, command.Xsl);

        if (created is not SchemaVersion version)
        {
            return created switch
            {
                ValidationFailed failed => failed,
                Error error => new ValidationFailed(error.Message),
                _ => throw new InvalidOperationException(),
            };
        }

        if (await db.SchemaVersions.AnyAsync(existing => existing.Major == version.Major && existing.Minor == version.Minor, cancellationToken))
        {
            return SchemaErrors.VersionExists(version.Name);
        }

        db.SchemaVersions.Add(version);
        audit.Write(AuditEventType.FormatChanged, "Добавлена версия формата", version.Name);
        await db.SaveChangesAsync(cancellationToken);

        // Новая версия может дать подписи, которых не хватало в прежних.
        schemas.InvalidateAll();
        logger.LogInformation("Загружена версия схемы {Version}", version.Name);

        return new SchemaVersionResponse(version.Id, version.Name, version.Major, version.Minor, version.IsActive, version.AddedAt, 0);
    }
}

internal sealed class UploadSchemaVersionEndpoint : IEndpoint
{
    private const long MaxFileSize = 20 * 1024 * 1024;

    public void Map(IEndpointRouteBuilder api) => api
        .MapPost("/formats", async (IFormFile xsd, IFormFile xsl, UploadSchemaVersionHandler handler, CancellationToken cancellationToken) =>
        {
            if ((CheckFile(xsd, "xsd", ".xsd") ?? CheckFile(xsl, "xsl", ".xsl")) is { } invalid)
            {
                return ((Result<SchemaVersionResponse, Conflict>)invalid).ToHttp();
            }

            var command = new UploadSchemaVersionCommand(await ReadAsync(xsd, cancellationToken), await ReadAsync(xsl, cancellationToken));

            return (await handler.Handle(command, cancellationToken)).ToHttp();
        })
        // Форма с файлами: защита от подделки запроса - cookie входа с SameSite=Strict не уходят с чужих сайтов.
        .DisableAntiforgery()
        .RequireAuthorization(Policies.Admin)
        .WithTags("Форматы записки")
        .WithSummary("Загрузка новой версии схемы")
        .WithDescription("multipart/form-data: xsd - схема, xsl - шаблон просмотра. Версия определяется по атрибуту SchemaVersion в XSD.");

    private static ValidationFailed? CheckFile(IFormFile file, string field, string extension)
    {
        if (!file.FileName.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
        {
            return ValidationFailed.For(field, $"Нужен файл {extension}");
        }

        return file.Length is 0 or > MaxFileSize
            ? ValidationFailed.For(field, "Файл пустой или больше 20 МБ")
            : null;
    }

    private static async Task<string> ReadAsync(IFormFile file, CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(file.OpenReadStream(), detectEncodingFromByteOrderMarks: true);

        return await reader.ReadToEndAsync(cancellationToken);
    }
}
