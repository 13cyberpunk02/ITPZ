namespace Itpz.Application.Common.Results;

/// <summary>
/// Результат операции: значение, ошибка предметной области или ошибка проверки данных.
/// <para>
/// Обработчик возвращает любой из вариантов как есть - <c>return user;</c>, <c>return new NotFound(...);</c>.
/// Для нескольких возможных ошибок указывается общий <see cref="Error"/>.
/// </para>
/// </summary>
public union Result<T, TError>(T, TError, ValidationFailed)
    where T : notnull
    where TError : Error;

/// <summary>Успех без значения (для команд). На HTTP - 204 No Content.</summary>
public readonly record struct Success;

public static class Result
{
    public static Success Success => default;
}
