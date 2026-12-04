using FluentValidation;

namespace Itpz.Application.Features.Files;

/// <summary>Правила имени файла и папки внутри итогового архива.</summary>
internal static class FileNames
{
    private static readonly char[] Forbidden = [.. Path.GetInvalidFileNameChars(), '\\', '/', ':', '*', '?', '"', '<', '>', '|'];

    public static bool IsValidName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name.Length <= 255 && name.Trim() == name && name is not ("." or "..") && name.IndexOfAny(Forbidden) < 0;

    /// <summary>Папка: пусто или имена через «/», без «..».</summary>
    public static bool IsValidFolder(string? folder) =>
        string.IsNullOrEmpty(folder) || (folder.Length <= 1000 && folder.Split('/').All(IsValidName));

    public static string NormalizeFolder(string? folder) => (folder ?? string.Empty).Replace('\\', '/').Trim('/').Trim();

    public static string Extension(string name) => Path.GetExtension(name).TrimStart('.').ToLowerInvariant();

    public static string Combine(string folder, string name) => folder.Length == 0 ? name : $"{folder}/{name}";

    public static IRuleBuilderOptions<T, string> FileName<T>(this IRuleBuilder<T, string> rule) => rule
        .Must(IsValidName).WithMessage("Недопустимое имя файла: без символов \\ / : * ? \" < > | и пробелов по краям, не длиннее 255 символов");

    public static IRuleBuilderOptions<T, string?> Folder<T>(this IRuleBuilder<T, string?> rule) => rule
        .Must(folder => IsValidFolder(NormalizeFolder(folder))).WithMessage("Недопустимый путь папки: имена через «/», без «..» и запрещённых символов");
}
