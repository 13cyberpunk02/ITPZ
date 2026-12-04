using System.Xml.Schema;

namespace Itpz.Application.Common.Schemas;

/// <summary>
/// Скомпилированная схема пояснительной записки: дерево элементов для построения форм
/// и набор XmlSchemaSet для проверки документов.
/// </summary>
public sealed class SchemaModel(string version, ElementDef root, XmlSchemaSet schemaSet)
{
    /// <summary>Версия из атрибута SchemaVersion корневого элемента, например «01.07».</summary>
    public string Version { get; } = version;

    public ElementDef Root { get; } = root;

    /// <summary>Скомпилированный набор для проверки XML (только чтение, потокобезопасен).</summary>
    public XmlSchemaSet SchemaSet { get; } = schemaSet;

    /// <summary>
    /// Элемент по пути из имён: «ExplanatoryNote/ProjectDecisionDocuments/Document».
    /// Понимает и XPath записки: «/ExplanatoryNote[1]/ProjectDecisionDocuments[1]/Document[3]».
    /// </summary>
    public ElementDef? Find(string path)
    {
        var steps = SchemaPath.Steps(path);

        if (steps.Count == 0 || steps[0] != Root.Name)
        {
            return null;
        }

        var current = Root;

        foreach (var step in steps.Skip(1))
        {
            if (current.Type is not ComplexDef complex || complex.FindChild(step) is not { } child)
            {
                return null;
            }

            current = child;
        }

        return current;
    }
}

public static class SchemaPath
{
    /// <summary>Имена шагов пути без индексов и без служебного «_value».</summary>
    public static IReadOnlyList<string> Steps(string path) => path
        .Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(step => step.Split('[')[0])
        .Where(step => step.Length > 0)
        .ToList();
}

/// <summary>Элемент схемы: имя, подпись, кратность и тип.</summary>
public sealed record ElementDef(
    string Name,
    string? Annotation,
    int MinOccurs,
    int? MaxOccurs,
    ElementType Type,
    string? FixedValue,
    IReadOnlyList<IdentityConstraint> Constraints)
{
    public bool IsRequired => MinOccurs > 0;

    public bool IsRepeatable => MaxOccurs is null or > 1;

    /// <summary>Подпись для пользователя: документация из схемы, иначе имя элемента.</summary>
    public string Label => Annotation ?? Name;
}

/// <summary>Тип элемента: простое значение или составной узел.</summary>
public union ElementType(SimpleTypeDef, ComplexDef);

/// <summary>Простой тип: базовый тип XSD и ограничения.</summary>
public sealed record SimpleTypeDef(
    string? Name,
    string BaseType,
    string? Annotation,
    IReadOnlyList<string> Patterns,
    int? Length,
    int? MinLength,
    int? MaxLength,
    string? MinInclusive,
    string? MaxInclusive,
    IReadOnlyList<EnumerationValue> Enumeration);

public sealed record EnumerationValue(string Value, string? Annotation);

/// <summary>Составной тип. Экземпляр общий для всех элементов этого типа.</summary>
public sealed class ComplexDef
{
    public required string? Name { get; init; }

    public string? Annotation { get; init; }

    public bool IsAbstract { get; init; }

    /// <summary>Имена базовых типов от ближайшего (для наследования в 01.07).</summary>
    public IReadOnlyList<string> BaseTypes { get; init; } = [];

    public IReadOnlyList<AttributeDef> Attributes { get; internal set; } = [];

    /// <summary>Модель содержимого; null - дочерних элементов нет.</summary>
    public Particle? Content { get; internal set; }

    /// <summary>Тип текстового значения для simpleContent; null - текста нет.</summary>
    public SimpleTypeDef? Text { get; internal set; }

    /// <summary>Все дочерние элементы в порядке схемы, включая элементы внутри выбора.</summary>
    public IEnumerable<ElementDef> Children => Content is { } content ? Elements(content) : [];

    public ElementDef? FindChild(string name) => Children.FirstOrDefault(child => child.Name == name);

    private static IEnumerable<ElementDef> Elements(Particle particle) => particle switch
    {
        ElementParticle element => [element.Element],
        SequenceParticle sequence => sequence.Items.SelectMany(Elements),
        ChoiceParticle choice => choice.Items.SelectMany(Elements),
    };
}

public sealed record AttributeDef(string Name, string? Annotation, bool IsRequired, string? FixedValue, SimpleTypeDef Type);

/// <summary>Часть модели содержимого: элемент, последовательность или выбор одного из вариантов.</summary>
public union Particle(ElementParticle, SequenceParticle, ChoiceParticle);

public sealed record ElementParticle(ElementDef Element);

public sealed record SequenceParticle(int MinOccurs, int? MaxOccurs, IReadOnlyList<Particle> Items);

public sealed record ChoiceParticle(int MinOccurs, int? MaxOccurs, IReadOnlyList<Particle> Items);

/// <summary>Ограничение уникальности или ссылки (xs:key, xs:unique, xs:keyref).</summary>
public sealed record IdentityConstraint(string Name, IdentityConstraintKind Kind, string Selector, IReadOnlyList<string> Fields, string? Refer);

public enum IdentityConstraintKind
{
    Key = 1,
    Unique = 2,
    KeyRef = 3,
}
