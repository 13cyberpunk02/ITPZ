using Itpz.Application.Common.Results;

namespace Itpz.Application.Features.Content;

internal static class ContentErrors
{
    public static NotFound SectionNotFound(string path) => new($"Раздел «{path}» не найден - возможно, его уже удалили. Обновите страницу.");

    public static readonly Conflict ChangedMeanwhile =
        new("Этот раздел только что изменил другой пользователь. Обновите раздел, чтобы увидеть его правки, и повторите сохранение.");

    public static readonly Conflict TooBusy = new("Записку сейчас сохраняют одновременно несколько человек - повторите через несколько секунд.");
}
