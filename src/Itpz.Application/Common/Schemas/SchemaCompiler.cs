using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Schema;
using Itpz.Application.Common.Results;

namespace Itpz.Application.Common.Schemas;

/// <summary>
/// Компиляция XSD в <see cref="SchemaModel"/>. Используются данные, которые .NET вычисляет при компиляции схемы:
/// итоговый тип элемента, развёрнутая модель содержимого и атрибуты с учётом наследования (xs:extension).
/// </summary>
public static partial class SchemaCompiler
{
    public const string RootElementName = "ExplanatoryNote";
    public const string VersionAttributeName = "SchemaVersion";

    private const int MaxReportedErrors = 10;

    public static Result<SchemaModel, Error> Compile(string xsd)
    {
        var set = new XmlSchemaSet { XmlResolver = null };
        var errors = new List<string>();
        set.ValidationEventHandler += (_, args) =>
        {
            if (args.Severity == XmlSeverityType.Error)
            {
                errors.Add(Describe(args.Exception));
            }
        };

        try
        {
            using var reader = XmlReader.Create(new StringReader(xsd), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            set.Add(null, reader);
            set.Compile();
        }
        catch (XmlSchemaException exception)
        {
            errors.Add(Describe(exception));
        }
        catch (XmlException exception)
        {
            errors.Add($"Файл не является правильным XML (строка {exception.LineNumber}): {exception.Message}");
        }

        if (errors.Count > 0)
        {
            return new ValidationFailed("Схема XSD содержит ошибки", new Dictionary<string, string[]> { ["xsd"] = [.. errors.Take(MaxReportedErrors)] });
        }

        if (set.GlobalElements[new XmlQualifiedName(RootElementName)] is not XmlSchemaElement rootElement)
        {
            return ValidationFailed.For("xsd", $"В схеме нет корневого элемента {RootElementName}");
        }

        ElementDef root;

        try
        {
            root = new Builder(set).Element(rootElement);
        }
        catch (NotSupportedException exception)
        {
            return ValidationFailed.For("xsd", exception.Message);
        }

        var version = root.Type is ComplexDef complex
            ? complex.Attributes.FirstOrDefault(attribute => attribute.Name == VersionAttributeName)?.FixedValue
            : null;

        if (version is null || !VersionFormat().IsMatch(version))
        {
            return ValidationFailed.For("xsd", $"У элемента {RootElementName} нет атрибута {VersionAttributeName} с фиксированным номером версии вида «01.07»");
        }

        return new SchemaModel(version, root, set);
    }

    public static (int Major, int Minor) ParseVersion(string version)
    {
        var parts = version.Split('.');

        return (int.Parse(parts[0]), int.Parse(parts[1]));
    }

    /// <summary>Номер версии из записки: «01.07» или «1.7»; null - не номер версии.</summary>
    public static (int Major, int Minor)? TryParseVersion(string? version)
    {
        var parts = (version ?? string.Empty).Trim().Split('.');

        return parts.Length == 2 && int.TryParse(parts[0], out var major) && int.TryParse(parts[1], out var minor) && major >= 0 && minor >= 0
            ? (major, minor)
            : null;
    }

    private static string Describe(XmlSchemaException exception) =>
        exception.LineNumber > 0 ? $"Строка {exception.LineNumber}: {exception.Message}" : exception.Message;

    [GeneratedRegex(@"^\d{2}\.\d{2}$")]
    private static partial Regex VersionFormat();

    /// <summary>Обход скомпилированной схемы. Составные и простые типы строятся один раз и переиспользуются.</summary>
    private sealed partial class Builder(XmlSchemaSet set)
    {
        private readonly Dictionary<XmlSchemaComplexType, ComplexDef> complexTypes = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<XmlSchemaSimpleType, SimpleTypeDef> simpleTypes = new(ReferenceEqualityComparer.Instance);

        public ElementDef Element(XmlSchemaElement element)
        {
            // Ссылка на глобальный элемент (ref=...): кратность берётся из ссылки, остальное - из самого элемента.
            var target = element.RefName.IsEmpty
                ? element
                : set.GlobalElements[element.RefName] as XmlSchemaElement ?? element;
            var schemaType = target.ElementSchemaType ?? element.ElementSchemaType
                ?? throw new NotSupportedException($"У элемента {target.QualifiedName.Name} не определён тип");

            ElementType type = schemaType switch
            {
                XmlSchemaComplexType complex => Complex(complex),
                XmlSchemaSimpleType simple => Simple(simple),
                _ => throw new NotSupportedException($"Неизвестный вид типа у элемента {target.QualifiedName.Name}"),
            };

            return new ElementDef(
                target.QualifiedName.Name,
                Documentation(element.Annotation) ?? Documentation(target.Annotation),
                Min(element.MinOccurs),
                Max(element.MaxOccurs),
                type,
                target.FixedValue,
                Constraints(target));
        }

        private ComplexDef Complex(XmlSchemaComplexType type)
        {
            if (complexTypes.TryGetValue(type, out var existing))
            {
                return existing;
            }

            var definition = new ComplexDef
            {
                Name = NullIfEmpty(type.Name),
                Annotation = Documentation(type.Annotation),
                IsAbstract = type.IsAbstract,
                BaseTypes = BaseTypeNames(type),
            };

            // Регистрируем до обхода содержимого - на случай рекурсивных типов.
            complexTypes[type] = definition;

            definition.Attributes = [.. type.AttributeUses.Values.Cast<XmlSchemaAttribute>().Select(Attribute)];
            definition.Text = type.ContentType == XmlSchemaContentType.TextOnly ? TextType(type) : null;
            definition.Content = Particle(type.ContentTypeParticle);

            return definition;
        }

        private Particle? Particle(XmlSchemaParticle? particle) => particle switch
        {
            null => null,
            XmlSchemaElement element => new ElementParticle(Element(element)),
            XmlSchemaSequence sequence => Sequence(sequence),
            XmlSchemaChoice choice => new ChoiceParticle(Min(choice.MinOccurs), Max(choice.MaxOccurs), Items(choice.Items)),
            XmlSchemaAll => throw new NotSupportedException("Конструкция xs:all не поддерживается"),
            XmlSchemaAny => throw new NotSupportedException("Конструкция xs:any не поддерживается"),
            // Пустое содержимое .NET представляет внутренним классом EmptyParticle.
            _ when particle.GetType().Name == "EmptyParticle" => null,
            _ => throw new NotSupportedException($"Конструкция {particle.GetType().Name} не поддерживается"),
        };

        /// <summary>
        /// Последовательность. Вложенные обязательные однократные последовательности раскрываются:
        /// при наследовании .NET склеивает содержимое базового и производного типа в sequence(sequence, sequence).
        /// </summary>
        private Particle? Sequence(XmlSchemaSequence sequence)
        {
            var items = Items(sequence.Items)
                .SelectMany(item => item is SequenceParticle { MinOccurs: 1, MaxOccurs: 1 } inner ? inner.Items : [item])
                .ToList();

            if (items.Count == 0)
            {
                return null;
            }

            return new SequenceParticle(Min(sequence.MinOccurs), Max(sequence.MaxOccurs), items);
        }

        private List<Particle> Items(XmlSchemaObjectCollection items) =>
            [.. items.Cast<XmlSchemaParticle>().Select(Particle).Where(item => item is not null).Select(item => item!.Value)];

        private AttributeDef Attribute(XmlSchemaAttribute attribute)
        {
            var target = attribute.RefName.IsEmpty
                ? attribute
                : set.GlobalAttributes[attribute.RefName] as XmlSchemaAttribute ?? attribute;
            var type = attribute.AttributeSchemaType ?? target.AttributeSchemaType
                ?? throw new NotSupportedException($"У атрибута {attribute.QualifiedName.Name} не определён тип");

            return new AttributeDef(
                attribute.QualifiedName.Name,
                Documentation(attribute.Annotation) ?? Documentation(target.Annotation),
                attribute.Use == XmlSchemaUse.Required,
                attribute.FixedValue ?? target.FixedValue,
                Simple(type));
        }

        /// <summary>Тип текста для simpleContent - ближайший простой тип в цепочке базовых.</summary>
        private SimpleTypeDef? TextType(XmlSchemaComplexType type)
        {
            var current = type.BaseXmlSchemaType;

            while (current is XmlSchemaComplexType complex)
            {
                current = complex.BaseXmlSchemaType;
            }

            return current is XmlSchemaSimpleType simple ? Simple(simple) : null;
        }

        /// <summary>Простой тип: ограничения собираются по всей цепочке наследования, ближайшие важнее.</summary>
        private SimpleTypeDef Simple(XmlSchemaSimpleType type)
        {
            if (simpleTypes.TryGetValue(type, out var existing))
            {
                return existing;
            }

            var patterns = new List<string>();
            int? length = null, minLength = null, maxLength = null;
            string? minInclusive = null, maxInclusive = null;
            List<EnumerationValue>? enumeration = null;

            for (var current = type; current is not null; current = current.BaseXmlSchemaType as XmlSchemaSimpleType)
            {
                if (current.Content is not XmlSchemaSimpleTypeRestriction restriction)
                {
                    continue;
                }

                var facets = restriction.Facets.Cast<XmlSchemaFacet>().ToList();

                // Шаблоны одного уровня объединяются по «или», разных уровней - должны выполняться все.
                var levelPatterns = facets.OfType<XmlSchemaPatternFacet>().Select(facet => facet.Value!).ToList();
                if (levelPatterns.Count > 0)
                {
                    patterns.Add(levelPatterns.Count == 1 ? levelPatterns[0] : string.Join('|', levelPatterns.Select(pattern => $"(?:{pattern})")));
                }

                length ??= Number(facets.OfType<XmlSchemaLengthFacet>().FirstOrDefault());
                minLength ??= Number(facets.OfType<XmlSchemaMinLengthFacet>().FirstOrDefault());
                maxLength ??= Number(facets.OfType<XmlSchemaMaxLengthFacet>().FirstOrDefault());
                minInclusive ??= facets.OfType<XmlSchemaMinInclusiveFacet>().FirstOrDefault()?.Value;
                maxInclusive ??= facets.OfType<XmlSchemaMaxInclusiveFacet>().FirstOrDefault()?.Value;

                var values = facets.OfType<XmlSchemaEnumerationFacet>().ToList();
                if (enumeration is null && values.Count > 0)
                {
                    enumeration = [.. values.Select(facet => new EnumerationValue(facet.Value!, Documentation(facet.Annotation)))];
                }
            }

            var definition = new SimpleTypeDef(
                NullIfEmpty(type.Name) ?? NullIfEmpty(type.QualifiedName.Name),
                BuiltInName(type),
                Documentation(type.Annotation),
                patterns,
                length,
                minLength,
                maxLength,
                minInclusive,
                maxInclusive,
                enumeration ?? []);

            simpleTypes[type] = definition;

            return definition;
        }

        private static IReadOnlyList<IdentityConstraint> Constraints(XmlSchemaElement element) =>
        [
            .. element.Constraints.Cast<XmlSchemaIdentityConstraint>().Select(constraint => new IdentityConstraint(
                constraint.Name ?? string.Empty,
                constraint switch
                {
                    XmlSchemaKeyref => IdentityConstraintKind.KeyRef,
                    XmlSchemaKey => IdentityConstraintKind.Key,
                    _ => IdentityConstraintKind.Unique,
                },
                constraint.Selector?.XPath ?? string.Empty,
                [.. constraint.Fields.Cast<XmlSchemaXPath>().Select(field => field.XPath ?? string.Empty)],
                (constraint as XmlSchemaKeyref)?.Refer.Name)),
        ];

        private static List<string> BaseTypeNames(XmlSchemaComplexType type)
        {
            var names = new List<string>();

            for (var current = type.BaseXmlSchemaType; current is XmlSchemaComplexType { Name: { Length: > 0 } name } complex; current = complex.BaseXmlSchemaType)
            {
                names.Add(name);
            }

            return names;
        }

        /// <summary>Встроенный тип XSD в его исходном написании: string, date, gYear, positiveInteger…</summary>
        private static string BuiltInName(XmlSchemaSimpleType type)
        {
            var code = type.Datatype?.TypeCode.ToString() ?? "String";

            return char.ToLowerInvariant(code[0]) + code[1..];
        }

        private static int? Number(XmlSchemaFacet? facet) => facet?.Value is { } value && int.TryParse(value, out var number) ? number : null;

        private static int Min(decimal value) => (int)Math.Min(value, int.MaxValue);

        private static int? Max(decimal value) => value == decimal.MaxValue ? null : (int)Math.Min(value, int.MaxValue);

        private static string? NullIfEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;

        /// <summary>Текст xs:documentation (предпочтительно на русском), пробелы схлопываются.</summary>
        private static string? Documentation(XmlSchemaAnnotation? annotation)
        {
            var documents = annotation?.Items.OfType<XmlSchemaDocumentation>().ToList() ?? [];
            var document = documents.FirstOrDefault(item => item.Language == "ru") ?? documents.FirstOrDefault();
            var text = document?.Markup is { } markup ? string.Concat(markup.Select(node => node?.InnerText)) : null;

            return string.IsNullOrWhiteSpace(text) ? null : WhiteSpace().Replace(text, " ").Trim();
        }

        [GeneratedRegex(@"\s+")]
        private static partial Regex WhiteSpace();
    }
}
