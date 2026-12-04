using System.Reflection;
using Itpz.Application.Common.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc;

namespace Itpz.Application.Common.Http;

/// <summary>HTML-страница, сформированная сервером.</summary>
public sealed record HtmlPage(string Html);

/// <summary>HTTP-ответ страницей или ошибкой.</summary>
public union ApiPage(ContentHttpResult, ProblemHttpResult) : IResult, IEndpointMetadataProvider
{
    /// <summary>Страница отображается изолированно: без скриптов, форм и внешних загрузок; только встроенные стили и картинки.</summary>
    private const string Policy = "default-src 'none'; img-src data:; style-src 'unsafe-inline'; font-src data:; sandbox allow-popups";

    public Task ExecuteAsync(HttpContext httpContext)
    {
        if (Value is ContentHttpResult)
        {
            httpContext.Response.Headers.ContentSecurityPolicy = Policy;
            httpContext.Response.Headers.XContentTypeOptions = "nosniff";
        }

        return ((IResult)Value!).ExecuteAsync(httpContext);
    }

    public static void PopulateMetadata(MethodInfo method, EndpointBuilder builder)
    {
        builder.Metadata.Add(new ProducesResponseTypeMetadata(StatusCodes.Status200OK, typeof(string), ["text/html"]));

        foreach (var status in ResultHttp.ErrorStatusCodes)
        {
            builder.Metadata.Add(new ProducesResponseTypeMetadata(status, typeof(ProblemDetails), ["application/problem+json"]));
        }
    }
}

public static class ApiPageHttp
{
    public static async Task<ApiPage> ToPage<TError>(this Task<Result<HtmlPage, TError>> pending)
        where TError : Error => await pending switch
        {
            HtmlPage page => TypedResults.Content(page.Html, "text/html; charset=utf-8"),
            TError error => ResultHttp.Problem(error),
            ValidationFailed failed => TypedResults.Problem(failed.Message, statusCode: StatusCodes.Status400BadRequest),
        };
}
