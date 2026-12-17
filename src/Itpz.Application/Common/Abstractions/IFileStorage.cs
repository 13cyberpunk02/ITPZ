namespace Itpz.Application.Common.Abstractions;

/// <summary>Хранилище содержимого файлов (S3). Ключ объекта задаёт вызывающий.</summary>
public interface IFileStorage
{
    /// <summary>Начало многочастной загрузки; возвращает её идентификатор.</summary>
    Task<string> StartUploadAsync(string key, CancellationToken cancellationToken);

    /// <summary>Загрузка части (номера с 1); возвращает ETag части.</summary>
    Task<string> UploadPartAsync(string key, string uploadId, int partNumber, ReadOnlyMemory<byte> content, CancellationToken cancellationToken);

    Task CompleteUploadAsync(string key, string uploadId, IReadOnlyList<(int PartNumber, string ETag)> parts, CancellationToken cancellationToken);

    Task AbortUploadAsync(string key, string uploadId, CancellationToken cancellationToken);

    /// <summary>Загрузка небольшого объекта одним запросом.</summary>
    Task PutAsync(string key, ReadOnlyMemory<byte> content, CancellationToken cancellationToken);

    /// <summary>Поток чтения объекта; вызывающий закрывает поток.</summary>
    Task<Stream> OpenReadAsync(string key, CancellationToken cancellationToken);

    /// <summary>Объекты с ключом, начинающимся с prefix, и время их изменения.</summary>
    Task<IReadOnlyList<(string Key, DateTimeOffset Modified)>> ListAsync(string prefix, CancellationToken cancellationToken);

    /// <summary>Удаление объектов; отсутствующие ключи не считаются ошибкой.</summary>
    Task DeleteAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken);
}
