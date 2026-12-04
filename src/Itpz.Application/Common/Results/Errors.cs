namespace Itpz.Application.Common.Results;

/// <summary>Ошибка предметной области. Каждый наследник соответствует одному HTTP-коду (см. ResultHttp).</summary>
public abstract record Error(string Message);

/// <summary>404: объект не найден или недоступен пользователю.</summary>
public sealed record NotFound(string Message) : Error(Message);

/// <summary>409: действие противоречит текущему состоянию (логин занят, проект завершён).</summary>
public sealed record Conflict(string Message) : Error(Message);

/// <summary>403: действие запрещено этому пользователю.</summary>
public sealed record Forbidden(string Message) : Error(Message);

/// <summary>401: не выполнен вход или сессия недействительна.</summary>
public sealed record Unauthorized(string Message) : Error(Message);

/// <summary>
/// 400: данные не прошли проверку. <see cref="Errors"/> - сообщения по полям (имена полей в camelCase).
/// </summary>
public sealed record ValidationFailed(string Message, IReadOnlyDictionary<string, string[]>? Errors = null)
{
    public static ValidationFailed For(string field, string message) =>
        new(message, new Dictionary<string, string[]> { [field] = [message] });
}
