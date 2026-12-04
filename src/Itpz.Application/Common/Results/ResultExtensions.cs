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

    /// <summary>
    /// Для раннего выхода: <c>if (found.Failed(out var project, out Result&lt;X, Error&gt; failure)) return failure;</c>
    /// </summary>
    public static bool Failed<T, TOut, TError>(this Result<T, TError> result, out T value, out Result<TOut, TError> failure)
        where T : notnull
        where TOut : notnull
        where TError : Error
    {
        (value, failure, var failed) = result switch
        {
            T success => (success, default(Result<TOut, TError>), false),
            TError error => (default(T)!, (Result<TOut, TError>)error, true),
            ValidationFailed invalid => (default(T)!, (Result<TOut, TError>)invalid, true),
        };

        return failed;
    }
}
