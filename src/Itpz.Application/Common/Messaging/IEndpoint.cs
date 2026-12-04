using Microsoft.AspNetCore.Routing;

namespace Itpz.Application.Common.Messaging;

/// <summary>Endpoint среза. Все реализации находятся и подключаются автоматически (см. MapEndpoints).</summary>
public interface IEndpoint
{
    /// <param name="api">Группа маршрутов с префиксом /api.</param>
    void Map(IEndpointRouteBuilder api);
}
