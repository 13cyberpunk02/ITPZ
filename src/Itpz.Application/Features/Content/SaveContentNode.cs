using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Http;
using Itpz.Application.Common.Messaging;
using Itpz.Application.Common.Results;
using Itpz.Application.Common.Schemas;
using Itpz.Application.Common.Validation;
using Itpz.Application.Features.Checks;
using Itpz.Application.Features.Workspaces;
using Itpz.Domain.Entities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using System.Xml.Linq;
using FluentValidation;

namespace Itpz.Application.Features.Content;

/// <summary>Дочерний элемент раздела при сохранении.</summary>
/// <param name="Name">Имя элемента по схеме.</param>
/// <param name="Value">Значение простого поля (пустое - поле не заполнено и не сохраняется).</param>
/// <param name="Keep">Адрес существующего вложенного раздела, который остаётся (с его содержимым). Не указан - создаётся новый пустой раздел.</param>
public sealed record ContentItemInput(string Name, string? Value = null, string? Keep = null);

/// <param name="Fingerprint">Отпечаток раздела из ответа на чтение.</param>
/// <param name="Attributes">Атрибуты раздела; пустое значение - атрибут убирается. Не указаны - не меняются.</param>
/// <param name="Text">Текстовое значение (для разделов вида «значение + атрибуты»).</param>
/// <param name="Items">Новый состав раздела. Вложенные разделы, которых нет в списке, удаляются. Не указан - состав не меняется.</param>
public sealed record SaveContentNodeRequest(
    string Fingerprint,
    Dictionary<string, string?>? Attributes = null,
    string? Text = null,
    IReadOnlyList<ContentItemInput>? Items = null);

internal sealed class SaveContentNodeValidator : AbstractValidator<SaveContentNodeRequest>
{
    public SaveContentNodeValidator()
    {
        RuleFor(request => request.Fingerprint).NotEmpty().WithName("Отпечаток раздела");
        RuleForEach(request => request.Items).ChildRules(item => item.RuleFor(input => input.Name).NotEmpty().WithName("Имя элемента"));
    }
}

public sealed record SaveContentNodeCommand(Guid WorkspaceId, string? Path, SaveContentNodeRequest Changes);

/// <summary>
/// Сохранение одного раздела. Конфликт определяется по отпечатку самого раздела, поэтому одновременная правка
/// разных разделов одной записки не мешает: при гонке на уровне строки документ перечитывается и правка применяется заново.
/// </summary>
public sealed class SaveContentNodeHandler(NoteWriter writer) : ICommandHandler<SaveContentNodeCommand, ContentNodeResponse, Error>
{
    public Task<Result<ContentNodeResponse, Error>> Handle(SaveContentNodeCommand command, CancellationToken cancellationToken) =>
        writer.WriteAsync(command.WorkspaceId, (_, document, format) => Apply(document, format, command), "Изменён раздел записки", cancellationToken);

    private static Result<XElement, Error> Apply(XDocument document, SchemaModel format, SaveContentNodeCommand command)
    {
        var changes = command.Changes;

        if (NoteXml.Find(document, command.Path) is not { } element)
        {
            return ContentErrors.SectionNotFound(command.Path ?? "/");
        }

        if (NoteXml.Fingerprint(element) != changes.Fingerprint)
        {
            return ContentErrors.ChangedMeanwhile;
        }

        if (format.Find(NoteXml.PathOf(element))?.Type.Value is not ComplexDef definition)
        {
            return ValidationFailed.For("path", "Это поле, а не раздел: его значение сохраняется вместе с родительским разделом");
        }

        if (changes.Attributes is { } attributes && SetAttributes(element, definition, attributes) is { } attributeError)
        {
            return attributeError;
        }

        if (changes.Items is { } items)
        {
            if (BuildChildren(element, definition, items).Failed(out var children, out Result<XElement, Error> childError))
            {
                return childError;
            }

            element.ReplaceNodes(children);
        }
        else if (definition.Text is not null)
        {
            element.Value = Unchanged(element.Value, changes.Text) ?? changes.Text?.Trim() ?? string.Empty;
        }

        return element;
    }

    /// <summary>Прежнее значение, если новое отличается от него только пробелами по краям.</summary>
    private static string? Unchanged(string? before, string? after) =>
        before is not null && after is not null && before.Trim().Length > 0 && before.Trim() == after.Trim() ? before : null;

    private static ValidationFailed? SetAttributes(XElement element, ComplexDef definition, Dictionary<string, string?> values)
    {
        foreach (var (name, value) in values)
        {
            if (definition.Attributes.FirstOrDefault(attribute => attribute.Name == name) is not { } attribute)
            {
                return ValidationFailed.For($"attributes.{name}", $"У раздела нет атрибута «{name}»");
            }

            var text = attribute.FixedValue ?? Unchanged(element.Attribute(name)?.Value, value) ?? value?.Trim();
            element.SetAttributeValue(name, string.IsNullOrEmpty(text) ? null : text);
        }

        return null;
    }

    /// <summary>
    /// Новый состав раздела в порядке схемы; порядок одинаковых элементов и элементов повторяемого выбора
    /// (подзаголовки, абзацы, таблицы текстового блока) - как прислал клиент.
    /// </summary>
    private static Result<List<XElement>, Error> BuildChildren(XElement element, ComplexDef definition, IReadOnlyList<ContentItemInput> items)
    {
        var order = SchemaOrder.Slots(definition);
        var built = new List<(int Order, XElement Element)>();

        // Прежние значения полей: неизменённое значение сохраняется как было, даже с пробелами по краям -
        // пересохранение раздела не должно менять в записке то, чего человек не трогал.
        var previous = element.Elements().Where(child => !child.HasElements).GroupBy(child => child.Name.LocalName).ToDictionary(group => group.Key, group => group.Select(child => child.Value).ToList());

        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index];

            if (definition.FindChild(item.Name) is not { } child)
            {
                return ValidationFailed.For($"items[{index}].name", $"В разделе «{definition.Annotation ?? element.Name.LocalName}» нет элемента «{item.Name}»");
            }

            if (child.Type.Value is ComplexDef)
            {
                if (item.Keep is { } keep)
                {
                    var existing = element.Elements(child.Name).FirstOrDefault(candidate => NoteXml.PathOf(candidate) == keep);

                    if (existing is null)
                    {
                        return ValidationFailed.For($"items[{index}].keep", $"Раздел «{keep}» не найден - обновите страницу");
                    }

                    built.Add((order[child.Name], new XElement(existing)));
                }
                else
                {
                    built.Add((order[child.Name], new XElement(child.Name)));
                }
            }
            else if (!string.IsNullOrWhiteSpace(item.Value))
            {
                var kept = previous.TryGetValue(child.Name, out var values) ? values.FirstOrDefault(value => value.Trim() == item.Value.Trim()) : null;

                if (kept is not null)
                {
                    values!.Remove(kept);
                }

                built.Add((order[child.Name], new XElement(child.Name, child.FixedValue ?? kept ?? item.Value.Trim())));
            }
        }

        var limits = SchemaOrder.EffectiveMax(definition);

        foreach (var group in built.GroupBy(entry => entry.Element.Name.LocalName))
        {
            var child = definition.FindChild(group.Key)!;

            if (limits.GetValueOrDefault(group.Key, child.MaxOccurs) is { } max && group.Count() > max)
            {
                return ValidationFailed.For("items", $"«{child.Label}» - не больше {max}");
            }
        }

        return built.OrderBy(entry => entry.Order).Select(entry => entry.Element).ToList();
    }
}

internal sealed class SaveContentNodeEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapPut("/workspaces/{id:guid}/content", (Guid id, string? path, SaveContentNodeRequest request, SaveContentNodeHandler handler, CancellationToken cancellationToken) =>
            handler.Handle(new SaveContentNodeCommand(id, path, request), cancellationToken).ToHttp())
        .Validate<SaveContentNodeRequest>()
        .RequireAuthorization()
        .WithTags("Записка")
        .WithSummary("Сохранение раздела записки")
        .WithDescription("Значения полей, атрибуты и состав вложенных разделов. Fingerprint - из ответа на чтение раздела.");
}
