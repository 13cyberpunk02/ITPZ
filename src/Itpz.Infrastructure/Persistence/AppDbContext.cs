using Microsoft.EntityFrameworkCore;
using Itpz.Application.Common.Abstractions;
using Itpz.Domain.Entities;

namespace Itpz.Infrastructure.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options), IAppDbContext
{
    public DbSet<User> Users => Set<User>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<SchemaVersion> SchemaVersions => Set<SchemaVersion>();

    public DbSet<Project> Projects => Set<Project>();

    public DbSet<NoteDocument> NoteDocuments => Set<NoteDocument>();

    public DbSet<NoteBackup> NoteBackups => Set<NoteBackup>();

    public DbSet<ValidationError> ValidationErrors => Set<ValidationError>();

    public DbSet<ProjectFile> ProjectFiles => Set<ProjectFile>();

    public DbSet<FilePart> FileParts => Set<FilePart>();

    public DbSet<FileSignature> FileSignatures => Set<FileSignature>();

    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    public DbSet<UserWord> UserWords => Set<UserWord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Перечисления хранятся строками: базу можно читать глазами, порядок значений не важен.
        configurationBuilder.Properties<Enum>().HaveConversion<string>().HaveMaxLength(32);
    }
}
