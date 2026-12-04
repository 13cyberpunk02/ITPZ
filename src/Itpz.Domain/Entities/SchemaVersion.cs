namespace Itpz.Domain.Entities;

/// <summary>Версия XML-схемы пояснительной записки (XSD + XSL для просмотра).</summary>
public sealed class SchemaVersion
{
    public int Id { get; init; }

    public int Major { get; init; }

    public int Minor { get; init; }

    public required string Xsd { get; set; }

    public required string Xsl { get; set; }

    /// <summary>Новые проекты создаются только по активным версиям.</summary>
    public bool IsActive { get; set; } = true;

    public DateTimeOffset AddedAt { get; init; }

    /// <summary>«01.07».</summary>
    public string Name => $"{Major:D2}.{Minor:D2}";
}
