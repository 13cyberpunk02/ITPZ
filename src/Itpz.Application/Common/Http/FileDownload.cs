using System.Reflection;
using Itpz.Application.Common.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc;

namespace Itpz.Application.Common.Http;

/// <summary>Файл для скачивания (небольшой, целиком в памяти).</summary>
public sealed record FileDownload(string FileName, string ContentType, byte[] Content);

/// <summary>Файл, который пишется прямо в ответ по мере формирования (например, архив).</summary>
public sealed record GeneratedDownload(string FileName, string ContentType, Func<Stream, CancellationToken, Task> Write);

/// <summary>Файл из хранилища для скачивания потоком; поток закрывается после отправки.</summary>
public sealed record StoredFileDownload(string FileName, string ContentType, Stream Content, long? Length = null);

/// <summary>HTTP-ответ скачивания: файл или ошибка.</summary>
public union ApiFile(FileContentHttpResult, FileStreamHttpResult, PushStreamHttpResult, ProblemHttpResult) : IResult, IEndpointMetadataProvider
{
    public Task ExecuteAsync(HttpContext httpContext) => ((IResult)Value!).ExecuteAsync(httpContext);

    public static void PopulateMetadata(MethodInfo method, EndpointBuilder builder)
    {
        builder.Metadata.Add(new ProducesResponseTypeMetadata(StatusCodes.Status200OK, typeof(byte[]), ["application/octet-stream"]));

        foreach (var status in ResultHttp.ErrorStatusCodes)
        {
            builder.Metadata.Add(new ProducesResponseTypeMetadata(status, typeof(ProblemDetails), ["application/problem+json"]));
        }
    }
}

public static class FileDownloadHttp
{
    public static async Task<ApiFile> ToFile<TError>(this Task<Result<FileDownload, TError>> pending)
        where TError : Error => await pending switch
        {
            FileDownload file => TypedResults.File(file.Content, file.ContentType, file.FileName),
            TError error => ResultHttp.Problem(error),
            ValidationFailed failed => TypedResults.Problem(failed.Message, statusCode: StatusCodes.Status400BadRequest),
        };

    public static async Task<ApiFile> ToFile<TError>(this Task<Result<StoredFileDownload, TError>> pending)
        where TError : Error => await pending switch
        {
            StoredFileDownload file => TypedResults.Stream(file.Content, file.ContentType, file.FileName),
            TError error => ResultHttp.Problem(error),
            ValidationFailed failed => TypedResults.Problem(failed.Message, statusCode: StatusCodes.Status400BadRequest),
        };

    public static async Task<ApiFile> ToFile<TError>(this Task<Result<GeneratedDownload, TError>> pending, CancellationToken cancellationToken)
        where TError : Error => await pending switch
        {
            GeneratedDownload file => TypedResults.Stream(stream => file.Write(stream, cancellationToken), file.ContentType, file.FileName),
            TError error => ResultHttp.Problem(error),
            ValidationFailed failed => TypedResults.Problem(failed.Message, statusCode: StatusCodes.Status400BadRequest),
        };
}
