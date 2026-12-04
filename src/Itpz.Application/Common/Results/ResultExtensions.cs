namespace Itpz.Application.Common.Results;

public static class ResultExtensions
{
    /// <summary>Преобразует значение успешного результата, ошибки передаёт как есть.</summary>
    public static Result<TOut, TError> Map<T, TOut, TError>(this Result<T, TError> result, Func<T, TOut> map)
        where T : notnull
        where TOut : notnull
        where TError : Error => result switch
        {
            T value => map(value),
            TError error => error,
            ValidationFailed failed => failed,
        };
}
