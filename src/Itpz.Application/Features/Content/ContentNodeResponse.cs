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
/// <param name="Problems">Ошибки последней проверки, которые исправляются в этом разделе.</param>
/// <param name="Trail">Названия разделов по пути от корня (корень не входит) до этого раздела: для заголовка и навигации.</param>
public sealed record ContentNodeResponse(
    string Path,
    string Name,
    string Fingerprint,
    IReadOnlyDictionary<string, string> Attributes,
    string? Text,
    IReadOnlyList<ContentItemResponse> Items,
    IReadOnlyList<SectionProblem> Problems,
    bool CanEdit,
    IReadOnlyList<string?> Trail)
{
    /// <param name="problems">Ошибки этого раздела и всех вложенных (Section, Path, Message).</param>
    public static ContentNodeResponse From(XElement element, ElementDef? definition, bool canEdit, IReadOnlyList<(string Section, string Path, string Message)> problems)
    {
        var path = NoteXml.PathOf(element);
        var complex = definition?.Type.Value as ComplexDef;

        return new ContentNodeResponse(
            path,
            element.Name.LocalName,
            NoteXml.Fingerprint(element),
            element.Attributes()
                .Where(attribute => !attribute.IsNamespaceDeclaration && attribute.Name.Namespace == XNamespace.None)
                .ToDictionary(attribute => attribute.Name.LocalName, attribute => attribute.Value),
            complex?.Text is not null || (!element.HasElements && !string.IsNullOrEmpty(element.Value)) ? element.Value : null,
            [.. element.Elements().Select(child => ContentItemResponse.From(child, complex?.FindChild(child.Name.LocalName), problems))],
            [.. problems.Where(problem => problem.Section == path).Select(problem => new SectionProblem(problem.Path, problem.Message))],
            canEdit,
            [.. element.AncestorsAndSelf().Reverse().Skip(1).Select(NoteXml.Title)]);
    }
}

/// <param name="Value">Значение простого поля.</param>
/// <param name="IsSection">Вложенный раздел - открывается своим запросом по Path.</param>
/// <param name="Title">Краткое название вложенного раздела (наименование, ФИО, имя файла).</param>
/// <param name="ProblemCount">Ошибок внутри вложенного раздела (вместе с его подразделами).</param>
public sealed record ContentItemResponse(string Name, string Path, bool IsSection, string? Value, string? Title, int ProblemCount)
{
    public static ContentItemResponse From(XElement element, ElementDef? definition, IReadOnlyList<(string Section, string Path, string Message)> problems)
    {
        var isSection = definition is not null ? definition.Type.Value is ComplexDef : element.HasElements || element.HasAttributes;
        var path = NoteXml.PathOf(element);

        return new ContentItemResponse(
            element.Name.LocalName,
            path,
            isSection,
            isSection ? null : element.Value,
            isSection ? NoteXml.Title(element) : null,
            isSection ? problems.Count(problem => problem.Section == path || problem.Section.StartsWith(path + "/", StringComparison.Ordinal)) : 0);
    }
}

/// <param name="Path">Точное место: поле, атрибут или сам раздел.</param>
public sealed record SectionProblem(string Path, string Message);
