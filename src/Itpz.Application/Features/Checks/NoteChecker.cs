using System.Text.RegularExpressions;
using System.Xml.Linq;
using System.Xml.Schema;
using Itpz.Application.Common.Schemas;
using Itpz.Application.Features.Content;

namespace Itpz.Application.Features.Checks;

/// <param name="Path">Место ошибки (поле, раздел или атрибут).</param>
/// <param name="Section">Раздел, который нужно открыть для исправления.</param>
public sealed record CheckProblem(string Path, string Section, string SectionLabel, string Message);

/// <summary>
/// Проверка записки по XSD. Сам факт ошибки и её место определяет стандартная проверка .NET,
/// а понятный текст строится по описанию схемы: подписи полей, кратность, ограничения значений.
/// </summary>
public static partial class NoteChecker
{
    public const int MaxProblems = 500;

    public static IReadOnlyList<CheckProblem> Check(XDocument document, SchemaModel format)
    {
        var problems = new List<CheckProblem>();
        var seen = new HashSet<(string, string)>();

        void Add(XElement location, string message, XObject? exact = null)
        {
            var section = SectionOf(location, format);
            var path = exact switch
            {
                XAttribute attribute => $"{NoteXml.PathOf(attribute.Parent!)}/@{attribute.Name.LocalName}",
                XElement element => NoteXml.PathOf(element),
                _ => NoteXml.PathOf(location),
            };

            if (problems.Count < MaxProblems && seen.Add((path, message)))
            {
                problems.Add(new CheckProblem(path, NoteXml.PathOf(section), SectionLabel(section, format), message));
            }
        }

        // 1. Собственный обход по модели схемы: каждый раздел и поле проверяются независимо,
        //    поэтому ошибки во вложенных разделах видны, даже если у родителя не хватает обязательных элементов.
        if (document.Root is { } root)
        {
            if (root.Name.LocalName != format.Root.Name)
            {
                Add(root, $"Корневой элемент должен называться «{format.Root.Name}»");
            }
            else
            {
                Walk(root, format.Root, Add);
            }
        }

        // 2. Стандартная проверка .NET - для того, что обход не покрывает (уникальность, ссылки, порядок элементов).
        var explained = problems.SelectMany(problem => new[] { problem.Path, problem.Section }).ToHashSet();

        document.Validate(format.SchemaSet, (sender, args) =>
        {
            if (args.Severity != XmlSeverityType.Error)
            {
                return;
            }

            switch (sender)
            {
                case XAttribute attribute when attribute.Parent is { } owner:
                    if (!explained.Contains($"{NoteXml.PathOf(owner)}/@{attribute.Name.LocalName}"))
                    {
                        Add(owner, AttributeProblem(attribute, format) ?? $"«{attribute.Name.LocalName}»: недопустимое значение", attribute);
                    }

                    break;
                case XElement element when !explained.Contains(NoteXml.PathOf(element)) && (element.Parent is null || !explained.Contains(NoteXml.PathOf(element.Parent))):
                    foreach (var (location, message, exact) in ElementProblems(element, args, format))
                    {
                        Add(location, message, exact);
                    }

                    break;
            }
        });

        return problems;
    }

    private static void Walk(XElement element, ElementDef definition, Action<XElement, string, XObject?> add)
    {
        if (definition.FixedValue is { } fixedValue && element.Value.Trim() != fixedValue)
        {
            add(element, $"«{definition.Label}»: должно быть «{fixedValue}»", element);
            return;
        }

        switch (definition.Type.Value)
        {
            case SimpleTypeDef simple:
                if (ValueRules.Check(element.Value, simple) is { } problem)
                {
                    add(element, $"«{definition.Label}»: {problem}", element);
                }

                break;

            case ComplexDef complex:
                foreach (var attribute in element.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration && attribute.Name.Namespace == XNamespace.None))
                {
                    if (AttributeProblem(attribute, complex) is { } attributeProblem)
                    {
                        add(element, attributeProblem, attribute);
                    }
                }

                foreach (var message in SectionProblems(element, complex))
                {
                    add(element, message, null);
                }

                foreach (var child in element.Elements())
                {
                    if (complex.FindChild(child.Name.LocalName) is { } childDefinition)
                    {
                        Walk(child, childDefinition, add);
                    }
                }

                break;
        }
    }

    private static string? AttributeProblem(XAttribute attribute, SchemaModel format) =>
        format.Find(NoteXml.PathOf(attribute.Parent!))?.Type.Value is ComplexDef complex
            ? AttributeProblem(attribute, complex)
            : null;

    private static string? AttributeProblem(XAttribute attribute, ComplexDef owner)
    {
        var name = attribute.Name.LocalName;

        if (owner.Attributes.FirstOrDefault(candidate => candidate.Name == name) is not { } definition)
        {
            return $"Атрибут «{name}» не предусмотрен форматом";
        }

        var label = definition.Annotation ?? name;

        if (definition.FixedValue is { } fixedValue)
        {
            return attribute.Value == fixedValue ? null : $"«{label}»: должно быть «{fixedValue}»";
        }

        return ValueRules.Check(attribute.Value, definition.Type) is { } problem ? $"«{label}»: {problem}" : null;
    }

    private static IEnumerable<(XElement Location, string Message, XObject? Exact)> ElementProblems(XElement element, ValidationEventArgs args, SchemaModel format)
    {
        var definition = format.Find(NoteXml.PathOf(element));

        if (definition is null)
        {
            yield return (element.Parent ?? element, $"Элемент «{element.Name.LocalName}» не предусмотрен форматом в этом разделе", element);
            yield break;
        }

        var found = false;

        switch (definition.Type.Value)
        {
            case SimpleTypeDef simple:
                yield return (element, $"«{definition.Label}»: {ValueRules.Check(element.Value, simple) ?? "недопустимое значение"}", element);
                yield break;

            case ComplexDef complex:
                foreach (var message in SectionProblems(element, complex))
                {
                    found = true;
                    yield return (element, message, null);
                }

                break;
        }

        // Ошибка относится к составу родителя (лишний или повторный элемент).
        if (!found && element.Parent is { } parent && format.Find(NoteXml.PathOf(parent))?.Type.Value is ComplexDef parentType)
        {
            foreach (var message in SectionProblems(parent, parentType))
            {
                found = true;
                yield return (parent, message, null);
            }
        }

        if (!found)
        {
            yield return (element, IdentityProblem(args.Message) ?? $"«{definition.Label}»: данные не соответствуют формату", element);
        }
    }

    /// <summary>Атрибуты, текст и состав раздела: чего не хватает и что лишнее.</summary>
    private static IEnumerable<string> SectionProblems(XElement element, ComplexDef type)
    {
        foreach (var attribute in type.Attributes.Where(attribute => attribute.IsRequired && element.Attribute(attribute.Name) is null))
        {
            yield return $"Не указано «{attribute.Annotation ?? attribute.Name}»";
        }

        if (type.Text is { } text && ValueRules.Check(element.Value, text) is { } textProblem)
        {
            yield return $"Значение: {textProblem}";
        }

        var counts = element.Elements().GroupBy(child => child.Name.LocalName).ToDictionary(group => group.Key, group => group.Count());

        foreach (var name in counts.Keys.Where(name => type.FindChild(name) is null))
        {
            yield return $"Элемент «{name}» не предусмотрен форматом в этом разделе";
        }

        if (type.Content is { } content)
        {
            foreach (var message in ContentProblems(content, counts))
            {
                yield return message;
            }
        }
    }

    private static IEnumerable<string> ContentProblems(Particle particle, Dictionary<string, int> counts)
    {
        switch (particle.Value)
        {
            case ElementParticle { Element: var element }:
                var count = counts.GetValueOrDefault(element.Name);

                if (count < element.MinOccurs)
                {
                    yield return element.MinOccurs == 1
                        ? $"Не заполнено «{element.Label}»"
                        : $"«{element.Label}»: нужно не меньше {element.MinOccurs}, сейчас {count}";
                }
                else if (element.MaxOccurs is { } max && count > max)
                {
                    yield return $"«{element.Label}»: не больше {max}, сейчас {count}";
                }

                break;

            case SequenceParticle sequence:
                if (sequence.MinOccurs == 0 && !Present(particle, counts))
                {
                    yield break;
                }

                foreach (var message in sequence.Items.SelectMany(item => ContentProblems(item, counts)))
                {
                    yield return message;
                }

                break;

            case ChoiceParticle choice:
                var chosen = choice.Items.Where(item => Present(item, counts)).ToList();

                if (chosen.Count == 0)
                {
                    if (choice.MinOccurs > 0)
                    {
                        yield return $"Нужно заполнить одно из: {Labels(choice)}";
                    }

                    yield break;
                }

                if (chosen.Count > 1 && choice.MaxOccurs == 1)
                {
                    yield return $"Можно заполнить только одно из: {Labels(choice)}";
                }

                foreach (var message in chosen.SelectMany(item => ContentProblems(item, counts)))
                {
                    yield return message;
                }

                break;
        }
    }

    private static bool Present(Particle particle, Dictionary<string, int> counts) => particle.Value switch
    {
        ElementParticle element => counts.ContainsKey(element.Element.Name),
        SequenceParticle sequence => sequence.Items.Any(item => Present(item, counts)),
        ChoiceParticle choice => choice.Items.Any(item => Present(item, counts)),
        _ => false,
    };

    private static string Labels(ChoiceParticle choice) => string.Join(", ", choice.Items.Select(item => item.Value switch
    {
        ElementParticle element => $"«{element.Element.Label}»",
        SequenceParticle sequence => string.Join(" + ", sequence.Items.Select(inner => inner.Value is ElementParticle element ? $"«{element.Element.Label}»" : "…")),
        _ => "…",
    }));

    /// <summary>Нарушения уникальности и ссылок (xs:unique, xs:key, xs:keyref).</summary>
    private static string? IdentityProblem(string message)
    {
        var value = QuotedValue().Match(message) is { Success: true } match ? match.Groups[1].Value : null;

        if (message.Contains("duplicate key sequence", StringComparison.OrdinalIgnoreCase))
        {
            return $"Значение «{value}» повторяется, а должно быть уникальным";
        }

        if (message.Contains("keyref", StringComparison.OrdinalIgnoreCase) || message.Contains("refer to some key", StringComparison.OrdinalIgnoreCase))
        {
            return $"Ссылка «{value}» не указывает ни на один существующий элемент";
        }

        return null;
    }

    /// <summary>Раздел для исправления: сам элемент, если он составной, иначе - его родитель.</summary>
    private static XElement SectionOf(XElement element, SchemaModel format) =>
        format.Find(NoteXml.PathOf(element))?.Type.Value is ComplexDef || element.Parent is null ? element : element.Parent;

    public static string SectionLabel(XElement section, SchemaModel format)
    {
        if (section.Parent is null)
        {
            return "Общие сведения";
        }

        var definition = format.Find(NoteXml.PathOf(section));
        var label = definition?.Label ?? section.Name.LocalName;

        if (definition?.IsRepeatable == true)
        {
            label += $" №{section.ElementsBeforeSelf(section.Name).Count() + 1}";
        }

        return NoteXml.Title(section) is { } title ? $"{label} «{title}»" : label;
    }

    [GeneratedRegex("'([^']*)'")]
    private static partial Regex QuotedValue();
}
