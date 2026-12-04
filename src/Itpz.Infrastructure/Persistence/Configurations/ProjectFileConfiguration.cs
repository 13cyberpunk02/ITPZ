using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Itpz.Domain.Entities;

namespace Itpz.Infrastructure.Persistence.Configurations;

internal sealed class ProjectFileConfiguration : IEntityTypeConfiguration<ProjectFile>
{
    public void Configure(EntityTypeBuilder<ProjectFile> builder)
    {
        builder.HasKey(file => file.Id);
        builder.Property(file => file.Id).ValueGeneratedNever();

        builder.Property(file => file.Name).HasMaxLength(260);
        builder.Property(file => file.Extension).HasMaxLength(32);
        builder.Property(file => file.RelativePath).HasMaxLength(1000);
        builder.Property(file => file.Checksum).HasMaxLength(8).IsFixedLength();
        builder.Property(file => file.StorageKey).HasMaxLength(512);
        builder.Property(file => file.UploadId).HasMaxLength(512);

        // В архиве проекта не может быть двух файлов с одним путём.
        builder.HasIndex(file => new { file.ProjectId, file.RelativePath, file.Name }).IsUnique();
        builder.HasIndex(file => file.StorageKey).IsUnique();

        builder.HasMany(file => file.Parts)
            .WithOne(part => part.File)
            .HasForeignKey(part => part.FileId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(file => file.Signatures)
            .WithOne(signature => signature.File)
            .HasForeignKey(signature => signature.FileId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
