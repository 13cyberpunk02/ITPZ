using Microsoft.EntityFrameworkCore;
using Itpz.Domain.Entities;

namespace Itpz.Application.Common.Abstractions;

/// <summary>База данных для обработчиков. Без репозиториев: запросы пишутся прямо в срезе.</summary>
public interface IAppDbContext
{
    DbSet<User> Users { get; }

    DbSet<RefreshToken> RefreshTokens { get; }

    DbSet<SchemaVersion> SchemaVersions { get; }

    DbSet<Project> Projects { get; }

    DbSet<NoteDocument> NoteDocuments { get; }

    DbSet<NoteBackup> NoteBackups { get; }

    DbSet<ValidationError> ValidationErrors { get; }

    DbSet<ProjectFile> ProjectFiles { get; }

    DbSet<FilePart> FileParts { get; }

    DbSet<FileSignature> FileSignatures { get; }

    DbSet<AuditEvent> AuditEvents { get; }

    DbSet<UserWord> UserWords { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
