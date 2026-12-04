using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Itpz.Domain.Entities;

namespace Itpz.Infrastructure.Persistence.Configurations;

internal sealed class FilePartConfiguration : IEntityTypeConfiguration<FilePart>
{
    public void Configure(EntityTypeBuilder<FilePart> builder)
    {
        builder.HasKey(part => part.Id);
        builder.Property(part => part.Id).UseIdentityAlwaysColumn();

        builder.Property(part => part.ETag).HasMaxLength(128);

        // uint в PostgreSQL без знакового аналога - храним в bigint.
        builder.Property(part => part.IncrementalCrc).HasConversion<long>();

        builder.HasIndex(part => new { part.FileId, part.PartNumber }).IsUnique();
    }
}
