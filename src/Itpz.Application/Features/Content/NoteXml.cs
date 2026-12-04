using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Itpz.Application.Features.Content;

/// <summary>Работа с XML записки: адреса разделов, поиск по адресу, отпечаток раздела и краткое название.</summary>
public static class NoteXml
{
    private const int MaxTitleLength = 200;

    public static XDocument Parse(string content)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreWhitespace = true };
        using var reader = XmlReader.Create(new StringReader(content), settings);

        return XDocument.Load(reader);
    }

    public static string Serialize(XDocument document)
    {
        // PostgreSQL не хранит XML-объявление: без него документ сохранился бы без заголовка с кодировкой.
        document.Declaration ??= new XDeclaration("1.0", "utf-8", null);
        var builder = new StringBuilder();
        var settings = new XmlWriterSettings { Indent = true, OmitXmlDeclaration = false, Encoding = new UTF8Encoding(false) };

        using (var writer = new Utf8StringWriter(builder))
        using (var xml = XmlWriter.Create(writer, settings))
        {
            document.Save(xml);
        }

        return builder.ToString();
    }

    /// <summary>Адрес раздела в виде XPath с номерами: /ExplanatoryNote[1]/ProjectDecisionDocuments[1]/Document[2].</summary>
    public static string PathOf(XElement element) => string.Concat(
        element.AncestorsAndSelf().Reverse().Select(step =>
            $"/{step.Name.LocalName}[{step.ElementsBeforeSelf(step.Name).Count() + 1}]"));

    /// <summary>Раздел по адресу; номер шага можно не указывать (значит [1]). Пустой адрес - корень.</summary>
    public static XElement? Find(XDocument document, string? path)
    {
        if (document.Root is not { } root)
        {
            return null;
        }

        var steps = (path ?? string.Empty).Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (steps.Length == 0)
        {
            return root;
        }

        if (ParseStep(steps[0]) is not { } first || first.Name != root.Name.LocalName || first.Index != 1)
        {
            return null;
        }

        var current = root;

        foreach (var step in steps.Skip(1))
        {
            if (ParseStep(step) is not { } parsed)
            {
                return null;
            }

            current = current.Elements().Where(child => child.Name.LocalName == parsed.Name).ElementAtOrDefault(parsed.Index - 1);

            if (current is null)
            {
                return null;
            }
        }

        return current;
    }

    /// <summary>Отпечаток содержимого раздела: по нему сохранение понимает, что раздел успели изменить.</summary>
    public static string Fingerprint(XElement element)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(element.ToString(SaveOptions.DisableFormatting)));

        return Convert.ToHexStringLower(bytes.AsSpan(0, 12));
    }

    /// <summary>
    /// Краткое название раздела для списков: ФИО, если есть фамилия; иначе первое заполненное «…Name»-поле;
    /// иначе первое заполненное значение внутри раздела.
    /// </summary>
    public static string? Title(XElement element)
    {
        var leaves = element.Descendants().Where(child => !child.HasElements && !string.IsNullOrWhiteSpace(child.Value)).ToList();

        if (leaves.Count == 0)
        {
            return null;
        }

        var surname = leaves.FirstOrDefault(leaf => leaf.Name.LocalName == "Surname");
        if (surname?.Parent is { } person)
        {
            var parts = new[] { "Surname", "Name", "Patronymic" }
                .Select(name => person.Element(name)?.Value.Trim())
                .Where(part => !string.IsNullOrEmpty(part));

            return Shorten(string.Join(' ', parts));
        }

        var named = leaves.FirstOrDefault(leaf => leaf.Name.LocalName.EndsWith("Name", StringComparison.Ordinal));

        return Shorten((named ?? leaves[0]).Value);
    }

    private static string Shorten(string text)
    {
        var line = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        return line.Length <= MaxTitleLength ? line : line[..(MaxTitleLength - 1)] + "…";
    }

    private static (string Name, int Index)? ParseStep(string step)
    {
        var bracket = step.IndexOf('[');

        if (bracket < 0)
        {
            return (step, 1);
        }

        return step.EndsWith(']') && int.TryParse(step[(bracket + 1)..^1], out var index) && index > 0
            ? (step[..bracket], index)
            : null;
    }

    private sealed class Utf8StringWriter(StringBuilder builder) : StringWriter(builder)
    {
        public override Encoding Encoding => Encoding.UTF8;
    }
}
