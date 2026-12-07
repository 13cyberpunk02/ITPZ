namespace Itpz.Application.Common.Schemas;

/// <summary>
/// Порядок дочерних элементов по схеме. Элементы повторяемого выбора или повторяемой последовательности
/// (например, «Подзаголовок, Текст, Таблица» в любом порядке и количестве) занимают одно общее место:
/// между собой они остаются в том порядке, в котором их расставил пользователь.
/// </summary>
public static class SchemaOrder
{
    /// <summary>Место каждого дочернего элемента: элементы с одинаковым местом не переставляются.</summary>
    public static IReadOnlyDictionary<string, int> Slots(ComplexDef type)
    {
        var slots = new Dictionary<string, int>();
        var next = 0;

        void Walk(Particle particle, int? shared)
        {
            switch (particle)
            {
                case ElementParticle element:
                    slots.TryAdd(element.Element.Name, shared ?? next++);
                    break;
                case SequenceParticle sequence:
                    var sequenceSlot = shared ?? (Repeats(sequence.MaxOccurs) ? next++ : null);
                    foreach (var item in sequence.Items) Walk(item, sequenceSlot);
                    break;
                case ChoiceParticle choice:
                    var choiceSlot = shared ?? (Repeats(choice.MaxOccurs) ? next++ : null);
                    foreach (var item in choice.Items) Walk(item, choiceSlot);
                    break;
            }
        }

        if (type.Content is { } content)
        {
            Walk(content, null);
        }

        return slots;
    }

    /// <summary>
    /// Сколько раз элемент может встретиться в разделе с учётом повторов окружающих выбора и последовательности:
    /// у «Сведений о техническом заказчике» своё ограничение - 1, но выбор повторяется без ограничения.
    /// null - без ограничения.
    /// </summary>
    public static IReadOnlyDictionary<string, int?> EffectiveMax(ComplexDef type)
    {
        var limits = new Dictionary<string, int?>();

        void Walk(Particle particle, int? factor)
        {
            switch (particle)
            {
                case ElementParticle element:
                    var own = Multiply(element.Element.MaxOccurs, factor);
                    limits[element.Element.Name] = limits.TryGetValue(element.Element.Name, out var known) ? Add(known, own) : own;
                    break;
                case SequenceParticle sequence:
                    foreach (var item in sequence.Items) Walk(item, Multiply(sequence.MaxOccurs, factor));
                    break;
                case ChoiceParticle choice:
                    foreach (var item in choice.Items) Walk(item, Multiply(choice.MaxOccurs, factor));
                    break;
            }
        }

        if (type.Content is { } content)
        {
            Walk(content, 1);
        }

        return limits;
    }

    private static int? Multiply(int? a, int? b) => a is { } x && b is { } y ? x * y : null;

    private static int? Add(int? a, int? b) => a is { } x && b is { } y ? x + y : null;

    private static bool Repeats(int? maxOccurs) => maxOccurs is null or > 1;
}
