using System.Text.Json.Serialization;
using Itpz.Application.Common.Schemas;

namespace Itpz.Application.Features.Schemas;

/// <summary>
/// Описание элемента схемы для построения формы: сам элемент и один уровень его содержимого.
/// Вложенные составные элементы запрашиваются отдельно по своему пути.
/// </summary>
public sealed record SchemaElementResponse(
    string Path,
    string Name,
    string Label,
    string? Annotation,
    int MinOccurs,
    int? MaxOccurs,
    string? FixedValue,
    SimpleTypeDef? Value,
    ComplexTypeResponse? Complex,
    IReadOnlyList<IdentityConstraint> Constraints)
{
    public static SchemaElementResponse From(string path, ElementDef element) => new(
        path,
        element.Name,
        element.Label,
        element.Annotation,
        element.MinOccurs,
        element.MaxOccurs,
        element.FixedValue,
        element.Type.Value as SimpleTypeDef,
        element.Type.Value is ComplexDef complex ? ComplexTypeResponse.From(path, complex) : null,
        element.Constraints);
}

public sealed record ComplexTypeResponse(
    string? Name,
    string? Annotation,
    IReadOnlyList<string> BaseTypes,
    IReadOnlyList<AttributeDef> Attributes,
    SimpleTypeDef? Text,
    ParticleResponse? Content)
{
    public static ComplexTypeResponse From(string path, ComplexDef complex) => new(
        complex.Name,
        complex.Annotation,
        complex.BaseTypes,
        complex.Attributes,
        complex.Text,
        complex.Content is { } content ? ParticleResponse.From(path, content) : null);
}

/// <summary>Часть модели содержимого. Поле kind: element, sequence или choice.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(ElementParticleResponse), "element")]
[JsonDerivedType(typeof(SequenceParticleResponse), "sequence")]
[JsonDerivedType(typeof(ChoiceParticleResponse), "choice")]
public abstract record ParticleResponse
{
    public static ParticleResponse From(string parentPath, Particle particle) => particle switch
    {
        ElementParticle element => new ElementParticleResponse(ChildElementResponse.From(parentPath, element.Element)),
        SequenceParticle sequence => new SequenceParticleResponse(sequence.MinOccurs, sequence.MaxOccurs, [.. sequence.Items.Select(item => From(parentPath, item))]),
        ChoiceParticle choice => new ChoiceParticleResponse(choice.MinOccurs, choice.MaxOccurs, [.. choice.Items.Select(item => From(parentPath, item))]),
    };
}

public sealed record ElementParticleResponse(ChildElementResponse Element) : ParticleResponse;

public sealed record SequenceParticleResponse(int MinOccurs, int? MaxOccurs, IReadOnlyList<ParticleResponse> Items) : ParticleResponse;

/// <summary>Выбор: в документе должен быть один из вариантов (MinOccurs = 0 - можно ни одного).</summary>
public sealed record ChoiceParticleResponse(int MinOccurs, int? MaxOccurs, IReadOnlyList<ParticleResponse> Items) : ParticleResponse;

/// <summary>Дочерний элемент: для простого - тип значения целиком, для составного - только имя типа (раскрывается своим запросом).</summary>
public sealed record ChildElementResponse(
    string Path,
    string Name,
    string Label,
    string? Annotation,
    int MinOccurs,
    int? MaxOccurs,
    string? FixedValue,
    bool IsComplex,
    string? TypeName,
    SimpleTypeDef? Value)
{
    public static ChildElementResponse From(string parentPath, ElementDef element) => new(
        $"{parentPath}/{element.Name}",
        element.Name,
        element.Label,
        element.Annotation,
        element.MinOccurs,
        element.MaxOccurs,
        element.FixedValue,
        element.Type.Value is ComplexDef,
        element.Type.Value switch
        {
            ComplexDef complex => complex.Name,
            SimpleTypeDef simple => simple.Name,
            _ => null,
        },
        element.Type.Value as SimpleTypeDef);
}
