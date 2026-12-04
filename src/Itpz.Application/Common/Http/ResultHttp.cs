using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Itpz.Application.Common.Results;
using ConflictError = Itpz.Application.Common.Results.Conflict;
using NotFoundError = Itpz.Application.Common.Results.NotFound;

namespace Itpz.Application.Common.Http;

/// <summary>Единственное место, где результат операции превращается в HTTP-ответ.</summary>
public static class ResultHttp
{
    internal static readonly int[] ErrorStatusCodes =
    [
        StatusCodes.Status401Unauthorized,
        StatusCodes.Status403Forbidden,
        StatusCodes.Status404NotFound,
        StatusCodes.Status409Conflict,
    ];

    public static ApiResult<T> ToHttp<T, TError>(this Result<T, TError> result)
        where T : notnull
        where TError : Error => result switch
        {
            T value => value is Success ? TypedResults.NoContent() : TypedResults.Ok(value),
            TError error => Problem(error),
            ValidationFailed failed => Validation(failed),
        };

    /// <summary>Для endpoint'ов вида <c>(cmd, handler, ct) => handler.Handle(cmd, ct).ToHttp()</c>.</summary>
    public static async Task<ApiResult<T>> ToHttp<T, TError>(this Task<Result<T, TError>> result)
        where T : notnull
        where TError : Error => (await result).ToHttp();

    public static ProblemHttpResult Problem(Error error)
    {
        var (status, title) = Describe(error);

        return TypedResults.Problem(detail: error.Message, statusCode: status, title: title);
    }

    public static ValidationProblem Validation(ValidationFailed failed) =>
        TypedResults.ValidationProblem(
            failed.Errors ?? new Dictionary<string, string[]> { [string.Empty] = [failed.Message] },
            detail: failed.Message,
            title: "Проверьте введённые данные");

    /// <summary>HTTP-код и заголовок для ошибки. Новый тип ошибки обязательно добавить сюда (проверяется тестом).</summary>
    public static (int Status, string Title) Describe(Error error) => error switch
    {
        NotFoundError => (StatusCodes.Status404NotFound, "Не найдено"),
        ConflictError => (StatusCodes.Status409Conflict, "Действие невозможно"),
        Forbidden => (StatusCodes.Status403Forbidden, "Недостаточно прав"),
        Unauthorized => (StatusCodes.Status401Unauthorized, "Требуется вход"),
        _ => (StatusCodes.Status500InternalServerError, "Внутренняя ошибка"),
    };

    internal static string FieldName(string propertyPath) =>
        string.Join('.', propertyPath.Split('.').Select(JsonNamingPolicy.CamelCase.ConvertName));
}
