using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Itpz.Domain.Entities;

namespace Itpz.Infrastructure.Persistence.Configurations;

internal sealed class ValidationErrorConfiguration : IEntityTypeConfiguration<ValidationError>
{
    public void Configure(EntityTypeBuilder<ValidationError> builder)
    {
        builder.HasKey(error => error.Id);
        builder.Property(error => error.Id).UseIdentityAlwaysColumn();

        builder.Property(error => error.Path).HasMaxLength(2000);
        builder.Property(error => error.Section).HasMaxLength(2000);
        builder.Property(error => error.SectionLabel).HasColumnType("text");
        builder.Property(error => error.Message).HasColumnType("text");

        builder.HasIndex(error => new { error.ProjectId, error.Section });
    }
}
