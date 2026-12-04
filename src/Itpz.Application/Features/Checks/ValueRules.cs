using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using Itpz.Application.Common.Schemas;

namespace Itpz.Application.Features.Checks;

/// <summary>Проверка значения простого типа по описанию из схемы; возвращает понятную причину или null.</summary>
public static class ValueRules
{
    private static readonly ConcurrentDictionary<string, Regex?> Patterns = new();

    private static readonly HashSet<string> TextTypes = ["string", "normalizedString", "token", "anyUri", "language", "name", "nCName", "id", "idRef"];

    public static string? Check(string raw, SimpleTypeDef type)
    {
        var value = type.BaseType == "string" ? raw : Collapse(raw);

        if (string.IsNullOrWhiteSpace(value))
        {
            return type.Enumeration.Count > 0 || type.MinLength is > 0 || type.Length is > 0 || !TextTypes.Contains(type.BaseType) || type.Patterns.Count > 0
                ? "не заполнено"
                : null;
        }

        if (BaseTypeProblem(value, type.BaseType) is { } baseProblem)
        {
            return baseProblem;
        }

        if (type.Enumeration.Count > 0 && type.Enumeration.All(option => option.Value != value))
        {
            return $"значение «{value}» не из списка допустимых";
        }

        var length = new StringInfo(value).LengthInTextElements;

        if (type.Length is { } exact && length != exact)
        {
            return $"должно быть ровно {Plural(exact, "символ", "символа", "символов")}";
        }

        if (type.MinLength is { } min && length < min)
        {
            return $"не короче {Plural(min, "символа", "символов", "символов")}";
        }

        if (type.MaxLength is { } max && length > max)
        {
            return $"не длиннее {Plural(max, "символа", "символов", "символов")} (сейчас {length})";
        }

        foreach (var pattern in type.Patterns)
        {
            if (Compile(pattern) is { } regex && !regex.IsMatch(value))
            {
                return $"значение «{value}» не подходит под требуемый формат";
            }
        }

        if (type.MinInclusive is { } low && Compare(value, low) < 0)
        {
            return $"не меньше {low}";
        }

        if (type.MaxInclusive is { } high && Compare(value, high) > 0)
        {
            return $"не больше {high}";
        }

        return null;
    }

    public static string Plural(int count, string one, string few, string many)
    {
        var lastTwo = count % 100;
        var last = count % 10;
        var word = lastTwo is >= 11 and <= 14 ? many : last switch
        {
            1 => one,
            >= 2 and <= 4 => few,
            _ => many,
        };

        return $"{count} {word}";
    }

    private static string? BaseTypeProblem(string value, string baseType) => baseType switch
    {
        "date" when !Regex.IsMatch(value, @"^\d{4}-\d{2}-\d{2}$") => "нужна дата в виде ГГГГ-ММ-ДД",
        "date" when !DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _) => $"даты {value} не существует",
        "gYear" when !Regex.IsMatch(value, @"^\d{4}$") => "нужен год из четырёх цифр",
        "integer" or "int" or "long" or "short" when !BigInteger.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _) =>
            "нужно целое число",
        "positiveInteger" when !(BigInteger.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0) =>
            "нужно целое число больше нуля",
        "nonNegativeInteger" when !BigInteger.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _) =>
            "нужно целое неотрицательное число",
        "decimal" or "double" or "float" when !decimal.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out _) =>
            "нужно число (дробная часть - через точку)",
        "boolean" when value is not ("true" or "false" or "1" or "0") => "нужно «да» или «нет»",
        _ => null,
    };

    private static int Compare(string value, string limit) =>
        decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var left) &&
        decimal.TryParse(limit, NumberStyles.Number, CultureInfo.InvariantCulture, out var right)
            ? left.CompareTo(right)
            : string.CompareOrdinal(value, limit);

    /// <summary>Шаблон XSD всегда описывает значение целиком.</summary>
    private static Regex? Compile(string pattern) => Patterns.GetOrAdd(pattern, source =>
    {
        try
        {
            return new Regex($"^(?:{source})$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));
        }
        catch (ArgumentException)
        {
            return null;
        }
    });

    private static string Collapse(string value) => string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
