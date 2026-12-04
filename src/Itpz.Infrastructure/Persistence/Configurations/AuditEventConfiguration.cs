using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Itpz.Domain.Entities;

namespace Itpz.Infrastructure.Persistence.Configurations;

internal sealed class AuditEventConfiguration : IEntityTypeConfiguration<AuditEvent>
{
    public void Configure(EntityTypeBuilder<AuditEvent> builder)
    {
        builder.HasKey(auditEvent => auditEvent.Id);
        builder.Property(auditEvent => auditEvent.Id).UseIdentityAlwaysColumn();

        builder.Property(auditEvent => auditEvent.UserName).HasMaxLength(300);
        builder.Property(auditEvent => auditEvent.Title).HasMaxLength(300);
        builder.Property(auditEvent => auditEvent.Entity).HasMaxLength(500);
        builder.Property(auditEvent => auditEvent.Details).HasColumnType("text");

        // Дополнительные поля - jsonb.
        builder.Property(auditEvent => auditEvent.Properties)
            .HasColumnType("jsonb")
            .HasConversion(
                properties => JsonSerializer.Serialize(properties, JsonSerializerOptions.Default),
                json => JsonSerializer.Deserialize<Dictionary<string, string>>(json, JsonSerializerOptions.Default) ?? new Dictionary<string, string>(),
                new ValueComparer<Dictionary<string, string>>(
                    (left, right) => left != null && right != null && left.Count == right.Count && !left.Except(right).Any(),
                    properties => properties.Aggregate(0, (hash, pair) => HashCode.Combine(hash, pair.Key, pair.Value)),
                    properties => new Dictionary<string, string>(properties)));

        // Журнал остаётся после удаления пользователя: ссылка обнуляется, ФИО сохранено в UserName.
        builder.HasOne(auditEvent => auditEvent.User)
            .WithMany()
            .HasForeignKey(auditEvent => auditEvent.UserId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(auditEvent => auditEvent.OccurredAt);
        builder.HasIndex(auditEvent => auditEvent.Type);
        builder.HasIndex(auditEvent => auditEvent.UserId);
    }
}
