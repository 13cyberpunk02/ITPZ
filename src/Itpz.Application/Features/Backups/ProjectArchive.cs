using System.Text.Json;
using System.Text.Json.Serialization;
using Itpz.Domain.Entities;

namespace Itpz.Application.Features.Backups;

/// <summary>
/// Резервная копия проекта (.itpz): архив TAR (формат PAX, имена в UTF-8). Первым идёт опись manifest.json,
/// за ней записка, записка до перевода формата (если есть) и все файлы проекта с подписями - по своим папкам.
/// TAR пишется и читается потоком: копия любого размера не держится в памяти и не кладётся на диск.
/// </summary>
public static class ProjectArchive
{
    public const string Extension = ".itpz";
    public const string ContentType = "application/x-tar";
    public const string FormatName = "itpz-project";
    public const int FormatVersion = 1;

    public const string ManifestEntry = "manifest.json";
    public const string NoteEntry = "note.xml";
    public const string BackupEntry = "note-before-upgrade.xml";

    /// <summary>Опись не бывает большой: одна строка на файл.</summary>
    public const int MaxManifestSize = 32 * 1024 * 1024;

    /// <summary>Записка в базе - столбец xml; на практике до нескольких мегабайт.</summary>
    public const int MaxNoteSize = 64 * 1024 * 1024;

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Файлы - по своим папкам, как в архиве для сдачи; путь в копии уникален, как пара «папка, имя» в проекте.</summary>
    public static string FileEntry(string folder, string name) => folder.Length > 0 ? $"files/{folder}/{name}" : $"files/{name}";

    /// <summary>Подписи - отдельно, в папке с именем файла: у разных файлов бывают подписи с одинаковыми именами.</summary>
    public static string SignatureEntry(string folder, string file, string signature) =>
        folder.Length > 0 ? $"signatures/{folder}/{file}/{signature}" : $"signatures/{file}/{signature}";
}

public sealed record ArchiveManifest(
    string Format,
    int Version,
    DateTimeOffset CreatedAt,
    ArchiveProject Project,
    string Note,
    ArchiveNoteBackup? Backup,
    IReadOnlyList<ArchiveFile> Files);

/// <param name="Schema">Версия формата записки, «01.06».</param>
public sealed record ArchiveProject(
    string Name,
    string? Code,
    string? Comment,
    ProjectType Type,
    ProjectStatus Status,
    bool IsPublic,
    string Schema,
    DateTimeOffset CreatedAt);

public sealed record ArchiveNoteBackup(string Schema, string Entry, string Lost, int Moved, DateTimeOffset CreatedAt);

public sealed record ArchiveFile(
    string Entry,
    string Name,
    string Folder,
    long Size,
    string Checksum,
    FileStatus Status,
    DateTimeOffset CreatedAt,
    IReadOnlyList<ArchiveSignature> Signatures);

public sealed record ArchiveSignature(string Entry, string Name, long Size, string Checksum);

/// <summary>
/// Поток из хранилища с заранее известной длиной: TarWriter пишет заголовок записи до данных и
/// требует длину, а поток ответа S3 её не сообщает. Перемотка не поддерживается - только чтение по порядку.
/// </summary>
internal sealed class KnownLengthStream(Stream inner, long length) : Stream
{
    private long position;

    public override bool CanRead => true;

    public override bool CanSeek => true;

    public override bool CanWrite => false;

    public override long Length => length;

    public override long Position
    {
        get => position;
        set
        {
            if (value != position)
            {
                throw new NotSupportedException();
            }
        }
    }

    public override int Read(byte[] buffer, int offset, int count) => Count(inner.Read(buffer, offset, count));

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
        Count(await inner.ReadAsync(buffer, cancellationToken));

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override long Seek(long offset, SeekOrigin origin) =>
        (origin, offset) switch
        {
            (SeekOrigin.Current, 0) => position,
            (SeekOrigin.Begin, var target) when target == position => position,
            _ => throw new NotSupportedException(),
        };

    public override void Flush()
    {
    }

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            inner.Dispose();
        }

        base.Dispose(disposing);
    }

    public override async ValueTask DisposeAsync()
    {
        await inner.DisposeAsync();
        await base.DisposeAsync();
    }

    private int Count(int read)
    {
        if (read == 0 && position != length)
        {
            throw new IOException($"Объект в хранилище короче ожидаемого: {position} из {length} байт");
        }

        position += read;

        return read;
    }
}
