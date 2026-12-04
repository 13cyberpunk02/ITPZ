using System.Text;
using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Http;
using Itpz.Application.Common.Messaging;
using Itpz.Application.Common.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Itpz.Application.Features.Schemas;

public enum SchemaFileKind
{
    Xsd = 1,
    Xsl = 2,
}

public sealed record DownloadSchemaFileQuery(int Id, SchemaFileKind Kind);

public sealed class DownloadSchemaFileHandler(IAppDbContext db) : IQueryHandler<DownloadSchemaFileQuery, FileDownload, NotFound>
{
    public async Task<Result<FileDownload, NotFound>> Handle(DownloadSchemaFileQuery query, CancellationToken cancellationToken)
    {
        var version = await db.SchemaVersions
            .Where(candidate => candidate.Id == query.Id)
            .Select(candidate => new { candidate.Major, candidate.Minor, Content = query.Kind == SchemaFileKind.Xsd ? candidate.Xsd : candidate.Xsl })
            .FirstOrDefaultAsync(cancellationToken);

        if (version is null)
        {
            return SchemaErrors.VersionNotFound;
        }

        var extension = query.Kind == SchemaFileKind.Xsd ? "xsd" : "xsl";

        return new FileDownload($"explanatorynote-{version.Major:D2}-{version.Minor:D2}.{extension}", "application/xml", Encoding.UTF8.GetBytes(version.Content));
    }
}

internal sealed class DownloadSchemaFileEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapGet("/formats/{id:int}/files/{kind:regex(^(xsd|xsl)$)}", (int id, string kind, DownloadSchemaFileHandler handler, CancellationToken cancellationToken) =>
            handler.Handle(new DownloadSchemaFileQuery(id, Enum.Parse<SchemaFileKind>(kind, ignoreCase: true)), cancellationToken).ToFile())
        .RequireAuthorization()
        .WithTags("Форматы записки")
        .WithSummary("Скачать XSD или XSL версии схемы")
        .WithDescription("kind: xsd или xsl.");
}
