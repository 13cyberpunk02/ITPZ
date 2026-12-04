using Itpz.Application.Common.Results;

namespace Itpz.Application.Features.Workspaces;

internal static class WorkspaceErrors
{
    /// <summary>И для несуществующего, и для чужого закрытого проекта - чтобы не раскрывать, что он есть.</summary>
    public static readonly NotFound NotFound = new("Проект не найден");

    public static readonly Forbidden NotOwner = new("Изменять проект может только его владелец или администратор");

    public static readonly Conflict IsDone = new("Проект завершён - изменения недоступны. Вернуть его в работу может администратор.");

    public static readonly Conflict InTrash = new("Проект в корзине - сначала восстановите его");

    public static readonly Conflict NotInTrash = new("Окончательно удалить можно только проект из корзины");

    public static readonly Forbidden ReopenAdminOnly = new("Вернуть завершённый проект в работу может только администратор");

    public static readonly NotFound TemplateNotFound = new("Шаблон не найден");

    public static readonly NotFound NewOwnerNotFound = new("Новый владелец не найден или заблокирован");
}
