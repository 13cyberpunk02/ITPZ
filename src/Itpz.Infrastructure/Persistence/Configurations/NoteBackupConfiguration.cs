using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Itpz.Domain.Entities;

namespace Itpz.Infrastructure.Persistence.Configurations;

internal sealed class NoteBackupConfiguration : IEntityTypeConfiguration<NoteBackup>
{
    public void Configure(EntityTypeBuilder<NoteBackup> builder)
    {
        builder.HasKey(backup => backup.ProjectId);
        builder.Property(backup => backup.Content).HasColumnType("xml");
        builder.Property(backup => backup.Lost).HasColumnType("jsonb");

        // Версию, к которой можно вернуть проект, удалить нельзя.
        builder.HasOne(backup => backup.SchemaVersion)
            .WithMany()
            .HasForeignKey(backup => backup.SchemaVersionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
