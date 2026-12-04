using Itpz.Application.Common.Results;

namespace Itpz.Application.Features.Users;

internal static class UserErrors
{
    public static readonly NotFound NotFound = new("Пользователь не найден");

    public static Conflict LoginTaken(string login) => new($"Логин «{login}» уже занят");

    public static readonly Conflict CannotDemoteSelf = new("Нельзя снять роль администратора с самого себя");

    public static readonly Conflict CannotBlockSelf = new("Нельзя заблокировать самого себя");
}
