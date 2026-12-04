using System.Xml.Linq;
using Itpz.Application.Common.Schemas;

namespace Itpz.Application.Features.Content;

/// <summary>
/// Раздел записки: свои атрибуты и текст, значения простых полей и список вложенных разделов.
/// Описание полей (подписи, ограничения, порядок) - в /api/formats/{id}/tree.
/// </summary>
/// <param name="Fingerprint">Передаётся обратно при сохранении: если раздел успели изменить, сохранение вернёт 409.</param>
/// <param name="Text">Текстовое значение раздела (для разделов вида «значение + атрибуты»).</param>
/// <param name="Items">Дочерние элементы в порядке документа.</param>
public sealed record ContentNodeResponse(
    string Path,
    string Name,
    string Fingerprint,
    IReadOnlyDictionary<string, string> Attributes,
    string? Text,
    IReadOnlyList<ContentItemResponse> Items,
    bool CanEdit)
{
    public static ContentNodeResponse From(XElement element, ElementDef? definition, bool canEdit)
    {
        var complex = definition?.Type.Value as ComplexDef;

        return new ContentNodeResponse(
            NoteXml.PathOf(element),
            element.Name.LocalName,
            NoteXml.Fingerprint(element),
            element.Attributes()
                .Where(attribute => !attribute.IsNamespaceDeclaration && attribute.Name.Namespace == XNamespace.None)
                .ToDictionary(attribute => attribute.Name.LocalName, attribute => attribute.Value),
            complex?.Text is not null || (!element.HasElements && !string.IsNullOrEmpty(element.Value)) ? element.Value : null,
            [.. element.Elements().Select(child => ContentItemResponse.From(child, complex?.FindChild(child.Name.LocalName)))],
            canEdit);
    }
}

/// <param name="Value">Значение простого поля.</param>
/// <param name="IsSection">Вложенный раздел - открывается своим запросом по Path.</param>
/// <param name="Title">Краткое название вложенного раздела (наименование, ФИО, имя файла).</param>
public sealed record ContentItemResponse(string Name, string Path, bool IsSection, string? Value, string? Title)
{
    public static ContentItemResponse From(XElement element, ElementDef? definition)
    {
        var isSection = definition is not null ? definition.Type.Value is ComplexDef : element.HasElements || element.HasAttributes;

        return new ContentItemResponse(
            element.Name.LocalName,
            NoteXml.PathOf(element),
            isSection,
            isSection ? null : element.Value,
            isSection ? NoteXml.Title(element) : null);
    }
}
