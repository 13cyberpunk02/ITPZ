namespace Itpz.Domain.Entities;

public enum UserRole
{
    /// <summary>Администратор: пользователи, схемы, все проекты, журнал.</summary>
    Admin = 1,

    /// <summary>Пользователь: свои и открытые проекты.</summary>
    User = 2,
}
