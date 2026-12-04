using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Itpz.Domain.Entities;

namespace Itpz.Infrastructure.Persistence.Configurations;

internal sealed class UserWordConfiguration : IEntityTypeConfiguration<UserWord>
{
    public void Configure(EntityTypeBuilder<UserWord> builder)
    {
        builder.HasKey(word => word.Id);
        builder.Property(word => word.Id).UseIdentityAlwaysColumn();

        builder.Property(word => word.Word).HasMaxLength(100);

        builder.HasOne(word => word.User)
            .WithMany()
            .HasForeignKey(word => word.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(word => new { word.UserId, word.Word }).IsUnique();
    }
}
