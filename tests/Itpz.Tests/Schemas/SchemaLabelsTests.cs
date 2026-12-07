using Itpz.Application.Common.Schemas;
using Itpz.Infrastructure.Schemas;

namespace Itpz.Tests.Schemas;

public sealed class SchemaLabelsTests
{
    private static string Xsd(string name) => BuiltInSchemas.All().Single(schema => schema.Name == name).Xsd;

    private static SchemaModel Compile(string xsd) => SchemaCompiler.Compile(xsd) switch
    {
        SchemaModel model => model,
        var other => throw new Xunit.Sdk.XunitException($"Схема не компилируется: {other}"),
    };

    [Fact]
    public void Missing_labels_of_an_early_version_are_taken_from_newer_versions()
    {
        var bare = Compile(Xsd("explanatorynote-01-05"));
        var enriched = Compile(SchemaLabels.Enrich(Xsd("explanatorynote-01-05"), [Xsd("explanatorynote-01-07"), Xsd("explanatorynote-01-06")]));

        var block = FindTextBlock(enriched);
        Assert.Equal("Подзаголовок", block.FindChild("SubTitle")!.Label);
        Assert.Equal("Текст", block.FindChild("Text")!.Label);
        Assert.Equal("Заголовок текстового блока", Assert.Single(block.Attributes, attribute => attribute.Name == "Title").Annotation);

        // Без подстановки в 01.05 подписей нет - проверка, что тест действительно что-то проверяет.
        Assert.Equal("SubTitle", FindTextBlock(bare).FindChild("SubTitle")!.Label);

        // Проверка документов по схеме не меняется: сама модель та же.
        Assert.Equal(bare.Version, enriched.Version);
    }

    [Fact]
    public void Schema_with_all_labels_is_returned_unchanged()
    {
        var xsd = Xsd("explanatorynote-01-07");

        Assert.Same(xsd, SchemaLabels.Enrich(xsd, []));
    }

    private static ComplexDef FindTextBlock(SchemaModel model)
    {
        var seen = new HashSet<ComplexDef>();
        var queue = new Queue<ComplexDef>([(ComplexDef)model.Root.Type.Value!]);
        while (queue.TryDequeue(out var type))
        {
            if (!seen.Add(type)) continue;
            if (type.Name == "tTextBlock") return type;
            foreach (var child in type.Children)
            {
                if (child.Type.Value is ComplexDef complex) queue.Enqueue(complex);
            }
        }

        throw new Xunit.Sdk.XunitException("Нет типа tTextBlock");
    }
}
