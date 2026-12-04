namespace Itpz.Application.Common.Abstractions;

/// <summary>Пользователь текущего запроса (из JWT).</summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }

    /// <summary>Идентификатор; исключение, если вход не выполнен (endpoint должен требовать авторизацию).</summary>
    Guid Id { get; }

    bool IsAdmin { get; }

    /// <summary>ФИО для журнала событий.</summary>
    string Name { get; }
}
