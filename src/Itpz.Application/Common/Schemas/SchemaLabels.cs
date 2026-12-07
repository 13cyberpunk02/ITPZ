using System.Xml.Linq;

namespace Itpz.Application.Common.Schemas;

/// <summary>
/// Подписи, которых нет в схеме. В ранних версиях формата (01.03, 01.05) у части элементов нет xs:documentation -
/// пользователь видел бы «SubTitle», «Text», «Title». Недостающее берётся из других версий того же формата:
/// элемент с тем же именем в том же типе (или, если подпись у имени везде одна, - просто с тем же именем).
/// Сама схема и проверка по ней не меняются: добавляются только подписи.
/// </summary>
public static class SchemaLabels
{
    private static readonly XNamespace Xs = "http://www.w3.org/2001/XMLSchema";
    private static readonly XNamespace Xml = XNamespace.Xml;

    /// <param name="donors">XSD других версий, от более новых к более старым.</param>
    public static string Enrich(string xsd, IEnumerable<string> donors)
    {
        var document = XDocument.Parse(xsd, LoadOptions.PreserveWhitespace);
        var missing = Declarations(document).Where(item => Documentation(item) is null).ToList();

        if (missing.Count == 0)
        {
            return xsd;
        }

        var byPlace = new Dictionary<string, string>();
        var byName = new Dictionary<string, string?>();

        foreach (var donor in donors)
        {
            XDocument parsed;
            try
            {
                parsed = XDocument.Parse(donor);
            }
            catch (System.Xml.XmlException)
            {
                continue;
            }

            foreach (var item in Declarations(parsed))
            {
                if (Documentation(item) is not { } text) continue;

                byPlace.TryAdd(Place(item), text);

                // Одно имя с разными подписями в разных местах - по имени не подставляем.
                var name = Name(item);
                if (!byName.TryGetValue(name, out var known)) byName[name] = text;
                else if (known != text) byName[name] = null;
            }
        }

        var changed = false;
        foreach (var item in missing)
        {
            var text = byPlace.GetValueOrDefault(Place(item)) ?? byName.GetValueOrDefault(Name(item));
            if (text is null) continue;

            item.AddFirst(new XElement(Xs + "annotation", new XElement(Xs + "documentation", new XAttribute(Xml + "lang", "ru"), text)));
            changed = true;
        }

        return changed ? document.ToString(SaveOptions.DisableFormatting) : xsd;
    }

    /// <summary>Объявления элементов и атрибутов с именем (ссылки ref подписываются по своему объявлению).</summary>
    private static IEnumerable<XElement> Declarations(XDocument document) =>
        document.Descendants().Where(item => (item.Name == Xs + "element" || item.Name == Xs + "attribute") && item.Attribute("name") is not null);

    private static string Name(XElement item) => (item.Name == Xs + "attribute" ? "@" : string.Empty) + item.Attribute("name")!.Value;

    /// <summary>Ближайший именованный предок (тип или элемент) и своё имя: «tTextBlock/SubTitle».</summary>
    private static string Place(XElement item)
    {
        var owner = item.Ancestors().FirstOrDefault(ancestor =>
            (ancestor.Name == Xs + "complexType" || ancestor.Name == Xs + "element") && ancestor.Attribute("name") is not null);

        return $"{owner?.Attribute("name")?.Value}/{Name(item)}";
    }

    private static string? Documentation(XElement item)
    {
        var texts = item.Elements(Xs + "annotation").Elements(Xs + "documentation").ToList();
        var text = (texts.FirstOrDefault(doc => (string?)doc.Attribute(Xml + "lang") == "ru") ?? texts.FirstOrDefault())?.Value.Trim();

        return string.IsNullOrEmpty(text) ? null : text;
    }
}
