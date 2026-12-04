using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Http;
using Itpz.Application.Common.Messaging;
using Itpz.Application.Common.Results;
using Itpz.Application.Common.Schemas;
using Itpz.Application.Common.Validation;
using Itpz.Application.Features.Workspaces;
using Itpz.Domain.Entities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Itpz.Application.Features.Content;

/// <param name="Path">Адрес раздела (XPath с номерами); пусто - корень записки.</param>
public sealed record GetContentNodeQuery(Guid WorkspaceId, string? Path);

public sealed class GetContentNodeHandler(IAppDbContext db, WorkspaceAccess access, SchemaCatalog formats) : IQueryHandler<GetContentNodeQuery, ContentNodeResponse, Error>
{
    public async Task<Result<ContentNodeResponse, Error>> Handle(GetContentNodeQuery query, CancellationToken cancellationToken)
    {
        if ((await access.FindAsync(query.WorkspaceId, WorkspaceAccessLevel.Read, cancellationToken, withNote: true)).Failed(out var project, out Result<ContentNodeResponse, Error> failure))
        {
            return failure;
        }

        var document = NoteXml.Parse(project.Note.Content);

        if (NoteXml.Find(document, query.Path) is not { } element)
        {
            return ContentErrors.SectionNotFound(query.Path ?? "/");
        }

        var format = await formats.GetAsync(project.SchemaVersionId, cancellationToken);
        var definition = format?.Find(NoteXml.PathOf(element));

        var problems = await ContentProblems.UnderAsync(db, project.Id, NoteXml.PathOf(element), cancellationToken);

        return ContentNodeResponse.From(element, definition, access.CanEdit(project.OwnerId, project.Status, project.DeletedAt), problems);
    }
}

internal sealed class GetContentNodeEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapGet("/workspaces/{id:guid}/content", (Guid id, string? path, GetContentNodeHandler handler, CancellationToken cancellationToken) =>
            handler.Handle(new GetContentNodeQuery(id, path), cancellationToken).ToHttp())
        .RequireAuthorization()
        .WithTags("Записка")
        .WithSummary("Раздел записки")
        .WithDescription("path - адрес раздела, например /ExplanatoryNote[1]/ProjectDecisionDocuments[1]/Document[2]; пусто - корень.");
}
