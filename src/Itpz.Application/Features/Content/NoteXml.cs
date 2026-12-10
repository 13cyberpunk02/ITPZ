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

    private static readonly XNamespace Xsi = "http://www.w3.org/2001/XMLSchema-instance";
    private static readonly XNamespace Xsd = "http://www.w3.org/2001/XMLSchema";

    /// <summary>
    /// Записка для выгрузки - в том виде, в каком её сдают: без XML-объявления, у корня
    /// xmlns:xsi, xmlns:xsd, xsi:noNamespaceSchemaLocation="explanatorynote-01-07.xsd" (по версии схемы),
    /// затем SchemaVersion и остальные атрибуты; отступ - два пробела.
    /// </summary>
    public static string Export(string content)
    {
        var document = Parse(content);

        if (document.Root is { } root)
        {
            var own = root.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration && attribute.Name != Xsi + "noNamespaceSchemaLocation").ToList();
            var version = root.Attribute("SchemaVersion")?.Value.Trim();
            var location = version is { Length: > 0 } ? $"explanatorynote-{version.Replace('.', '-')}.xsd" : root.Attribute(Xsi + "noNamespaceSchemaLocation")?.Value;

            root.RemoveAttributes();
            root.Add(new XAttribute(XNamespace.Xmlns + "xsi", Xsi.NamespaceName), new XAttribute(XNamespace.Xmlns + "xsd", Xsd.NamespaceName));

            if (location is not null)
            {
                root.Add(new XAttribute(Xsi + "noNamespaceSchemaLocation", location));
            }

            root.Add(own.Where(attribute => attribute.Name == "SchemaVersion"));
            root.Add(own.Where(attribute => attribute.Name != "SchemaVersion"));
        }

        var builder = new StringBuilder();
        var settings = new XmlWriterSettings { Indent = true, IndentChars = "  ", NewLineChars = "\n", NewLineHandling = NewLineHandling.None, OmitXmlDeclaration = true, Encoding = new UTF8Encoding(false) };

        using (var writer = new Utf8StringWriter(builder))
        using (var xml = XmlWriter.Create(writer, settings))
        {
            document.Root?.Save(xml);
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

    /// <summary>
    /// Отпечаток раздела: по нему сохранение понимает, что раздел успели изменить. Учитывает атрибуты и поля
    /// самого раздела и состав вложенных разделов, но не их содержимое: вложенные разделы сохраняются отдельно,
    /// со своими отпечатками, и правка в них не должна мешать сохранить поля самого раздела.
    /// </summary>
    public static string Fingerprint(XElement element)
    {
        var shallow = new XElement(
            element.Name,
            element.Attributes(),
            element.HasElements
                ? element.Elements().Select(child => child.HasElements || child.HasAttributes ? new XElement(child.Name) : new XElement(child))
                : element.Value);
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(shallow.ToString(SaveOptions.DisableFormatting)));

        return Convert.ToHexStringLower(bytes.AsSpan(0, 12));
    }

    /// <summary>
    /// Краткое название раздела для списков и заголовков: по собственным полям раздела (ФИО или наименование
    /// с номером и датой), иначе по первому вложенному разделу, иначе первое заполненное значение.
    /// </summary>
    public static string? Title(XElement element)
    {
        // Сначала собственные поля раздела: наименование документа не должно подменяться ФИО
        // участника или именем файла из вложенных разделов.
        if (Describe(element) is { } own)
        {
            return Shorten(own);
        }

        // Раздел-обёртка над организацией или человеком («Заказчик» → «Организация») подписывается ими.
        // Списки (например, перечень документов) не подписываются: у каждого документа своя подпись.
        foreach (var child in element.Elements().Where(child => Parties.Contains(child.Name.LocalName)))
        {
            if (Describe(child) is { } party)
            {
                return Shorten(party);
            }
        }

        return null;
    }

    /// <summary>Вложенные разделы с организацией или человеком, по которым подписывается раздел-обёртка.</summary>
    private static readonly HashSet<string> Parties = ["Organization", "ForeignOrganization", "IP", "Person", "Owner"];

    /// <summary>
    /// Подпись по прямым полям раздела: ФИО человека или наименование с номером и датой -
    /// «Градостроительный план № РФ-02 от 10.03.2026».
    /// </summary>
    private static string? Describe(XElement element)
    {
        string? Field(string name) => element.Element(element.Name.Namespace + name)?.Value.Trim() is { Length: > 0 } value ? value : null;

        var leaves = element.Elements().Where(child => !child.HasElements && !string.IsNullOrWhiteSpace(child.Value)).ToList();

        if (leaves.Count == 0)
        {
            return null;
        }

        if (Field("Surname") is not null)
        {
            return string.Join(' ', new[] { Field("Surname"), Field("Name"), Field("Patronymic") }.Where(part => part is not null));
        }

        // Адрес: «ул. Садовая, д.107, лит. А, пом. 9Н» - по улице, дому и помещению.
        if (Field("Street") is not null || Field("Building") is not null)
        {
            return string.Join(", ", new[] { Field("City") ?? Field("Settlement"), Field("Street"), Field("Building"), Field("Room") }.Where(part => part is not null));
        }

        var name = leaves.FirstOrDefault(leaf => leaf.Name.LocalName.EndsWith("Name", StringComparison.Ordinal))?.Value.Trim();
        var number = Field("DocNumber") ?? Field("Number");
        var date = Field("DocDate") is { } raw && DateOnly.TryParseExact(raw, "yyyy-MM-dd", out var day) ? day.ToString("dd.MM.yyyy") : null;

        if (name is null && number is null)
        {
            return leaves[0].Value;
        }

        string?[] parts = [name, number is null ? null : $"№ {number}", date is null ? null : $"от {date}"];

        return string.Join(' ', parts.Where(part => part is not null));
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
