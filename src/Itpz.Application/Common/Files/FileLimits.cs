namespace Itpz.Application.Common.Files;

public static class FileLimits
{
    /// <summary>Размер части при загрузке (S3 требует не меньше 5 МБ для всех частей, кроме последней).</summary>
    public const int PartSize = 8 * 1024 * 1024;

    /// <summary>Наибольший размер файла: 50 ГБ (S3 допускает до 10 000 частей).</summary>
    public const long MaxFileSize = 50L * 1024 * 1024 * 1024;

    public const int MaxSignatureSize = 1024 * 1024;
}
