using Itpz.Application.Common.Http;
using Itpz.Application.Common.Messaging;
using Itpz.Application.Common.Results;
using Itpz.Application.Common.Schemas;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Itpz.Application.Features.Schemas;

/// <param name="Path">Путь из имён элементов или XPath записки; пусто - корневой элемент.</param>
public sealed record GetSchemaElementQuery(int VersionId, string? Path);

public sealed class GetSchemaElementHandler(SchemaCatalog schemas) : IQueryHandler<GetSchemaElementQuery, SchemaElementResponse, NotFound>
{
    public async Task<Result<SchemaElementResponse, NotFound>> Handle(GetSchemaElementQuery query, CancellationToken cancellationToken)
    {
        if (await schemas.GetAsync(query.VersionId, cancellationToken) is not { } model)
        {
            return SchemaErrors.VersionNotFound;
        }

        var path = string.IsNullOrWhiteSpace(query.Path) ? model.Root.Name : string.Join('/', SchemaPath.Steps(query.Path));

        return model.Find(path) is { } element
            ? SchemaElementResponse.From(path, element)
            : SchemaErrors.ElementNotFound(path);
    }
}

internal sealed class GetSchemaElementEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapGet("/formats/{id:int}/tree", (int id, string? path, GetSchemaElementHandler handler, CancellationToken cancellationToken) =>
            handler.Handle(new GetSchemaElementQuery(id, path), cancellationToken).ToHttp())
        .RequireAuthorization()
        .WithTags("Форматы записки")
        .WithSummary("Описание элемента схемы")
        .WithDescription("Элемент по пути (например, ExplanatoryNote/ProjectDecisionDocuments/Document) и один уровень его содержимого - для построения формы.");
}
