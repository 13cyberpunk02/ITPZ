namespace Itpz.Domain.Entities;

public enum ProjectStatus
{
    /// <summary>В работе.</summary>
    Draft = 1,

    /// <summary>Завершён: только чтение.</summary>
    Done = 2,

    /// <summary>Шаблон для новых проектов.</summary>
    Template = 3,
}
