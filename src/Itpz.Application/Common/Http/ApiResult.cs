using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc;
using Itpz.Application.Common.Results;

namespace Itpz.Application.Common.Http;

/// <summary>
/// HTTP-ответ endpoint'а: 200 с данными, 204 без данных, ошибка (ProblemDetails) или ошибки полей.
/// Сам описывает возможные ответы для OpenAPI/Scalar.
/// </summary>
public union ApiResult<T>(Ok<T>, NoContent, ProblemHttpResult, ValidationProblem) : IResult, IEndpointMetadataProvider
{
    public Task ExecuteAsync(HttpContext httpContext) => ((IResult)Value!).ExecuteAsync(httpContext);

    public static void PopulateMetadata(MethodInfo method, EndpointBuilder builder)
    {
        builder.Metadata.Add(typeof(T) == typeof(Success)
            ? new ProducesResponseTypeMetadata(StatusCodes.Status204NoContent)
            : new ProducesResponseTypeMetadata(StatusCodes.Status200OK, typeof(T), ["application/json"]));
        builder.Metadata.Add(new ProducesResponseTypeMetadata(StatusCodes.Status400BadRequest, typeof(HttpValidationProblemDetails), ["application/problem+json"]));

        foreach (var status in ResultHttp.ErrorStatusCodes)
        {
            builder.Metadata.Add(new ProducesResponseTypeMetadata(status, typeof(ProblemDetails), ["application/problem+json"]));
        }
    }
}
