using Itpz.Application.Common.Schemas;
using Itpz.Application.Features.Checks;

namespace Itpz.Tests.Checks;

public sealed class ValueRulesTests
{
    private static SimpleTypeDef Type(string baseType = "string", string[]? patterns = null, int? length = null, int? maxLength = null, string? min = null, string[]? options = null) =>
        new(null, baseType, null, patterns ?? [], length, null, maxLength, min, null, [.. (options ?? []).Select(value => new EnumerationValue(value, null))]);

    [Theory]
    [InlineData(1, "1 символ")]
    [InlineData(3, "3 символа")]
    [InlineData(5, "5 символов")]
    [InlineData(11, "11 символов")]
    [InlineData(21, "21 символ")]
    [InlineData(112, "112 символов")]
    public void Plural_forms_are_russian(int count, string expected) =>
        Assert.Equal(expected, ValueRules.Plural(count, "символ", "символа", "символов"));

    [Fact]
    public void Explains_each_kind_of_restriction()
    {
        Assert.Equal("нужна дата в виде ГГГГ-ММ-ДД", ValueRules.Check("31.12.2026", Type("date")));
        Assert.Null(ValueRules.Check("2026-12-31", Type("date")));
        Assert.Equal("даты 2026-02-30 не существует", ValueRules.Check("2026-02-30", Type("date")));
        Assert.Equal("нужен год из четырёх цифр", ValueRules.Check("26", Type("gYear")));
        Assert.Equal("нужно целое число больше нуля", ValueRules.Check("0", Type("positiveInteger")));
        Assert.Equal("значение «X» не из списка допустимых", ValueRules.Check("X", Type(options: ["A", "B"])));
        Assert.Equal("должно быть ровно 11 символов", ValueRules.Check("123", Type(length: 11)));
        Assert.Equal("не длиннее 4 символов (сейчас 6)", ValueRules.Check("абвгде", Type(maxLength: 4)));
        Assert.Equal("значение «12-AB» не подходит под требуемый формат", ValueRules.Check("12-AB", Type(patterns: [@"\d{2}-\d{2}"])));
        Assert.Equal("не меньше 1900", ValueRules.Check("1800", Type("integer", min: "1900")));
        Assert.Equal("не заполнено", ValueRules.Check("  ", Type(options: ["A"])));
        Assert.Null(ValueRules.Check("", Type()));
    }
}
