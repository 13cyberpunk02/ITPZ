using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Itpz.Domain.Entities;

namespace Itpz.Infrastructure.Persistence.Configurations;

internal sealed class FileSignatureConfiguration : IEntityTypeConfiguration<FileSignature>
{
    public void Configure(EntityTypeBuilder<FileSignature> builder)
    {
        builder.HasKey(signature => signature.Id);
        builder.Property(signature => signature.Id).ValueGeneratedNever();

        builder.Property(signature => signature.Name).HasMaxLength(260);
        builder.Property(signature => signature.Checksum).HasMaxLength(8).IsFixedLength();
        builder.Property(signature => signature.StorageKey).HasMaxLength(512);

        builder.HasIndex(signature => signature.FileId);
        builder.HasIndex(signature => signature.StorageKey).IsUnique();
    }
}
