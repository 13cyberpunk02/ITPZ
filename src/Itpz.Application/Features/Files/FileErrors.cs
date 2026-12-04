using Itpz.Application.Common.Results;

namespace Itpz.Application.Features.Files;

internal static class FileErrors
{
    public static readonly NotFound NotFound = new("Файл не найден");

    public static readonly NotFound SignatureNotFound = new("Подпись не найдена");

    public static Conflict NameTaken(string path) => new($"В проекте уже есть файл «{path}»");

    public static Conflict SignatureTaken(string name) => new($"У файла уже есть подпись «{name}»");

    public static readonly Conflict NotUploading = new("Файл уже загружен - загрузка частей не нужна");

    public static readonly Conflict StillUploading = new("Файл ещё загружается");

    public static readonly Conflict InUse = new("Файл используется в записке - сначала уберите его из раздела");
}
