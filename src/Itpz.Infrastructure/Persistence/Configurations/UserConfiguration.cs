using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Itpz.Domain.Entities;

namespace Itpz.Infrastructure.Persistence.Configurations;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.HasKey(user => user.Id);
        builder.Property(user => user.Id).ValueGeneratedNever();

        builder.Property(user => user.Login).HasMaxLength(64);
        builder.HasIndex(user => user.Login).IsUnique();

        builder.Property(user => user.PasswordHash).HasMaxLength(256);
        builder.Property(user => user.LastName).HasMaxLength(100);
        builder.Property(user => user.FirstName).HasMaxLength(100);
        builder.Property(user => user.MiddleName).HasMaxLength(100);
        builder.Property(user => user.Email).HasMaxLength(256);
        builder.Property(user => user.Phone).HasMaxLength(32);

        builder.Ignore(user => user.FullName);

        // Сессии удаляются вместе с пользователем.
        builder.HasMany(user => user.RefreshTokens)
            .WithOne(token => token.User)
            .HasForeignKey(token => token.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
