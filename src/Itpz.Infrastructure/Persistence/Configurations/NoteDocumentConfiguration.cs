using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Itpz.Domain.Entities;

namespace Itpz.Infrastructure.Persistence.Configurations;

internal sealed class NoteDocumentConfiguration : IEntityTypeConfiguration<NoteDocument>
{
    public void Configure(EntityTypeBuilder<NoteDocument> builder)
    {
        builder.HasKey(note => note.ProjectId);

        // Тип xml: PostgreSQL проверяет, что документ правильно сформирован.
        builder.Property(note => note.Content).HasColumnType("xml");

        // Системный столбец xmin как маркер версии: вторая одновременная правка получит конфликт.
        builder.Property(note => note.Version).IsRowVersion();
    }
}
