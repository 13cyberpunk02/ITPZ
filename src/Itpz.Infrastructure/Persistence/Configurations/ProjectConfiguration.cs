using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Itpz.Domain.Entities;

namespace Itpz.Infrastructure.Persistence.Configurations;

internal sealed class ProjectConfiguration : IEntityTypeConfiguration<Project>
{
    public void Configure(EntityTypeBuilder<Project> builder)
    {
        builder.HasKey(project => project.Id);
        builder.Property(project => project.Id).ValueGeneratedNever();

        builder.Property(project => project.Name).HasMaxLength(500);
        builder.Property(project => project.Code).HasMaxLength(100);
        builder.Property(project => project.Comment).HasMaxLength(2000);

        // Пользователя с проектами удалить нельзя - сначала передать проекты другому владельцу.
        builder.HasOne(project => project.Owner)
            .WithMany()
            .HasForeignKey(project => project.OwnerId)
            .OnDelete(DeleteBehavior.Restrict);

        // Версию схемы, по которой есть проекты, удалить нельзя.
        builder.HasOne(project => project.SchemaVersion)
            .WithMany()
            .HasForeignKey(project => project.SchemaVersionId)
            .OnDelete(DeleteBehavior.Restrict);

        // Записка, ошибки проверки и файлы принадлежат проекту и удаляются вместе с ним.
        builder.HasOne(project => project.Note)
            .WithOne(note => note.Project)
            .HasForeignKey<NoteDocument>(note => note.ProjectId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(project => project.Backup)
            .WithOne(backup => backup.Project)
            .HasForeignKey<NoteBackup>(backup => backup.ProjectId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(project => project.ValidationErrors)
            .WithOne(error => error.Project)
            .HasForeignKey(error => error.ProjectId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(project => project.Files)
            .WithOne(file => file.Project)
            .HasForeignKey(file => file.ProjectId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(project => project.OwnerId);
        builder.HasIndex(project => project.Status);
        builder.HasIndex(project => project.DeletedAt);
    }
}
