using System.Xml.Linq;
using Itpz.Application.Common.Schemas;

namespace Itpz.Application.Features.Upgrades;

/// <summary>Значение, которому нет места в новой версии формата.</summary>
/// <param name="Path">Адрес в прежней записке.</param>
/// <param name="Where">Раздел по-человечески: «Общие сведения › Сведения о застройщике».</param>
/// <param name="Label">Подпись поля по прежней версии.</param>
public sealed record LostValue(string Path, string Where, string Label, string Value);

/// <param name="Moved">Перенесено заполненных значений.</param>
/// <param name="Renamed">Разделы и поля, найденные под другим именем (по совпадающей подписи в схеме).</param>
public sealed record Conversion(XDocument Document, int Moved, IReadOnlyList<LostValue> Lost, IReadOnlyList<string> Renamed);

/// <summary>
/// Перенос записки на другую версию формата. Идёт по новой схеме и для каждого её элемента берёт из прежней
/// записки элементы с тем же именем (если имя поменялось, а подпись в схеме та же - тоже переносит).
/// Порядок - как в новой схеме; лишние повторы, элементы, которых нет в новой схеме, и сменившие
/// простое значение на раздел (и наоборот) не переносятся и попадают в список потерь со своими значениями.
/// Значения не правятся: если новое ограничение не выполнено, это покажет проверка.
/// </summary>
public static class NoteConverter
{
    public static Conversion Convert(XDocument source, SchemaModel from, SchemaModel to)
    {
        var state = new State(from);
        var root = Convert(source.Root!, from.Root, to.Root, state);
        root.SetAttributeValue(SchemaCompiler.VersionAttributeName, to.Version);

        return new Conversion(new XDocument(root), state.Moved, state.Lost, state.Renamed.Distinct().ToList());
    }

    private sealed class State(SchemaModel from)
    {
        public SchemaModel From { get; } = from;

        public int Moved { get; set; }

        public List<LostValue> Lost { get; } = [];

        public List<string> Renamed { get; } = [];
    }

    private static XElement Convert(XElement source, ElementDef? sourceDef, ElementDef target, State state)
    {
        var result = new XElement(target.Name);

        switch (target.Type.Value)
        {
            case SimpleTypeDef:
                if (source.HasElements)
                {
                    foreach (var child in source.Elements()) LoseAll(child, state);
                }
                else
                {
                    CopyText(source, result, target.FixedValue, state);
                }

                CopyAttributes(source, result, [], state);
                return result;

            case ComplexDef complex:
                CopyAttributes(source, result, complex.Attributes, state);

                if (!source.HasElements && source.Value.Trim().Length > 0)
                {
                    // Было простым значением, стало разделом без текста - значение не теряется молча.
                    if (complex.Text is not null) CopyText(source, result, null, state);
                    else state.Lost.Add(new LostValue(Content.NoteXml.PathOf(source), Where(source.Parent ?? source, state), sourceDef?.Label ?? source.Name.LocalName, source.Value.Trim()));
                }

                CopyChildren(source, sourceDef?.Type.Value as ComplexDef, complex, result, state);
                return result;
        }

        return result;
    }

    private static void CopyText(XElement source, XElement result, string? fixedValue, State state)
    {
        if (fixedValue is not null)
        {
            result.Value = fixedValue;
            return;
        }

        if (source.Value.Length == 0)
        {
            return;
        }

        result.Value = source.Value;
        state.Moved++;
    }

    private static void CopyAttributes(XElement source, XElement result, IReadOnlyList<AttributeDef> attributes, State state)
    {
        foreach (var attribute in attributes.Where(attribute => attribute.FixedValue is not null))
        {
            result.SetAttributeValue(attribute.Name, attribute.FixedValue);
        }

        foreach (var attribute in source.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration))
        {
            var name = attribute.Name.LocalName;

            if (name == SchemaCompiler.VersionAttributeName && source.Parent is null)
            {
                continue;
            }

            if (attributes.FirstOrDefault(definition => definition.Name == name) is { } definition)
            {
                if (definition.FixedValue is null)
                {
                    result.SetAttributeValue(name, attribute.Value);
                    if (attribute.Value.Length > 0) state.Moved++;
                }
            }
            else if (attribute.Value.Length > 0)
            {
                state.Lost.Add(new LostValue(Content.NoteXml.PathOf(source) + "/@" + name, Where(source, state), name, attribute.Value));
            }
        }
    }

    private static void CopyChildren(XElement source, ComplexDef? sourceType, ComplexDef target, XElement result, State state)
    {
        var pending = source.Elements().ToList();
        var position = pending.Select((element, index) => (element, index)).ToDictionary(pair => pair.element, pair => pair.index);
        var slots = SchemaOrder.Slots(target);
        var limits = SchemaOrder.EffectiveMax(target);
        var built = new List<(int Slot, int Position, XElement Element)>();
        var targets = target.Children.DistinctBy(child => child.Name).ToList();
        var byName = targets.ToDictionary(child => child.Name);

        // Переименованные: в новой схеме нет такого имени, но есть элемент с той же подписью, которому нечего переносить.
        var renames = new Dictionary<string, ElementDef>();
        if (sourceType is not null)
        {
            var present = pending.Select(element => element.Name.LocalName).ToHashSet();

            foreach (var name in present.Where(name => !byName.ContainsKey(name)))
            {
                if (sourceType.FindChild(name) is not { Annotation: { Length: > 0 } label }) continue;

                var candidates = targets.Where(child => child.Annotation == label && !present.Contains(child.Name) && !renames.ContainsValue(child)).ToList();
                if (candidates.Count == 1)
                {
                    renames[name] = candidates[0];
                    state.Renamed.Add($"{name} → {candidates[0].Name}");
                }
            }
        }

        foreach (var definition in targets)
        {
            var oldNames = renames.Where(pair => pair.Value == definition).Select(pair => pair.Key).Append(definition.Name).ToHashSet();
            var matches = pending.Where(element => oldNames.Contains(element.Name.LocalName)).ToList();
            var limit = limits.GetValueOrDefault(definition.Name, definition.MaxOccurs) ?? int.MaxValue;

            foreach (var (element, index) in matches.Select((element, index) => (element, index)))
            {
                pending.Remove(element);

                if (index >= limit)
                {
                    LoseAll(element, state);
                    continue;
                }

                built.Add((slots[definition.Name], position[element], Convert(element, sourceType?.FindChild(element.Name.LocalName), definition, state)));
            }
        }

        // Порядок схемы; внутри повторяемого выбора (абзацы, таблицы) - как было в записке.
        foreach (var entry in built.OrderBy(entry => entry.Slot).ThenBy(entry => entry.Position))
        {
            result.Add(entry.Element);
        }

        foreach (var element in pending)
        {
            LoseAll(element, state);
        }
    }

    /// <summary>Все заполненные значения элемента (и его вложенных) - в список потерь.</summary>
    private static void LoseAll(XElement element, State state)
    {
        foreach (var leaf in element.DescendantsAndSelf())
        {
            foreach (var attribute in leaf.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration && attribute.Value.Length > 0))
            {
                state.Lost.Add(new LostValue(Content.NoteXml.PathOf(leaf) + "/@" + attribute.Name.LocalName, Where(leaf, state), attribute.Name.LocalName, attribute.Value));
            }

            if (!leaf.HasElements && leaf.Value.Trim().Length > 0)
            {
                var path = Content.NoteXml.PathOf(leaf);
                state.Lost.Add(new LostValue(path, Where(leaf.Parent ?? leaf, state), state.From.Find(path)?.Label ?? leaf.Name.LocalName, leaf.Value.Trim()));
            }
        }
    }

    /// <summary>Разделы над элементом по подписям прежней схемы, без корня: не больше двух последних.</summary>
    private static string Where(XElement section, State state)
    {
        var labels = section.AncestorsAndSelf()
            .Where(element => element.Parent is not null)
            .Reverse()
            .Select(element => state.From.Find(Content.NoteXml.PathOf(element))?.Label ?? element.Name.LocalName)
            .ToList();

        return labels.Count == 0 ? "Общие сведения" : string.Join(" › ", labels.TakeLast(2));
    }
}
