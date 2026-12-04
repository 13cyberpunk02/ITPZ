using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Itpz.Domain.Entities;

namespace Itpz.Infrastructure.Persistence.Configurations;

internal sealed class SchemaVersionConfiguration : IEntityTypeConfiguration<SchemaVersion>
{
    public void Configure(EntityTypeBuilder<SchemaVersion> builder)
    {
        builder.HasKey(version => version.Id);
        builder.Property(version => version.Id).UseIdentityAlwaysColumn();

        builder.HasIndex(version => new { version.Major, version.Minor }).IsUnique();

        builder.Property(version => version.Xsd).HasColumnType("text");
        builder.Property(version => version.Xsl).HasColumnType("text");

        builder.Ignore(version => version.Name);
    }
}
