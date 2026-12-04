using Itpz.Application.Common.Results;
using Itpz.Application.Common.Schemas;
using Itpz.Infrastructure.Schemas;

namespace Itpz.Tests.Schemas;

public sealed class SchemaCompilerTests
{
    private static readonly Lazy<SchemaModel> V0107 = new(() => Compile("explanatorynote-01-07"));

    private static SchemaModel Compile(string name)
    {
        var files = BuiltInSchemas.All().Single(schema => schema.Name == name);

        return SchemaCompiler.Compile(files.Xsd) switch
        {
            SchemaModel model => model,
            Error error => throw new Xunit.Sdk.XunitException(error.Message),
            ValidationFailed failed => throw new Xunit.Sdk.XunitException(string.Join("; ", failed.Errors?.SelectMany(pair => pair.Value) ?? [failed.Message])),
        };
    }

    [Theory]
    [InlineData("explanatorynote-01-03", "01.03")]
    [InlineData("explanatorynote-01-05", "01.05")]
    [InlineData("explanatorynote-01-06", "01.06")]
    [InlineData("explanatorynote-01-07", "01.07")]
    public void Built_in_schemas_compile_and_report_version(string name, string version)
    {
        var model = Compile(name);

        Assert.Equal(version, model.Version);
        Assert.Equal("ExplanatoryNote", model.Root.Name);
        Assert.Equal("Корневой элемент - пояснительная записка", model.Root.Annotation);
    }

    [Fact]
    public void Finds_elements_by_name_path_and_by_note_xpath()
    {
        var model = V0107.Value;

        var assurance = model.Find("ExplanatoryNote/DesignerAssurance");
        var document = model.Find("/ExplanatoryNote[1]/ProjectDecisionDocuments[1]/Document[3]");

        Assert.NotNull(assurance);
        Assert.Equal("tTextBlock", Assert.IsType<ComplexDef>(assurance.Type.Value).Name);
        Assert.StartsWith("Заверение проектной организации", assurance.Annotation);
        Assert.NotNull(document);
        Assert.True(document.IsRepeatable);
        Assert.Null(model.Find("ExplanatoryNote/NoSuchElement"));
        Assert.Null(model.Find("Other/DesignerAssurance"));
    }

    [Fact]
    public void Document_content_has_choice_of_file_details_or_link()
    {
        var document = Assert.IsType<ComplexDef>(V0107.Value.Find("ExplanatoryNote/ProjectDecisionDocuments/Document")!.Type.Value);

        var choice = Assert.IsType<ChoiceParticle>(Flatten(document.Content!.Value).Single(particle => particle.Value is ChoiceParticle).Value);
        var options = choice.Items.Select(item => item.Value).OfType<ElementParticle>().Select(item => item.Element.Name).ToList();

        Assert.Contains("File", options);
        Assert.Contains("Link", options);
        Assert.Contains(document.Children, child => child.Name == "DocDate" && child.Type.Value is SimpleTypeDef { BaseType: "date" });
    }

    [Fact]
    public void Inherited_fields_come_from_abstract_base_type()
    {
        var model = V0107.Value;
        var person = AllComplexTypes(model.Root).First(type => type.Name == "tPersonSNILS");

        // Поля базового абстрактного типа идут первыми, затем - собственные поля производного, в одной последовательности.
        Assert.Equal(["tAbstractPerson"], person.BaseTypes);
        Assert.Equal(["Surname", "Name", "Patronymic", "SNILS", "PostAddress", "Email"], person.Children.Select(child => child.Name));
        Assert.IsType<SequenceParticle>(person.Content!.Value.Value);
        Assert.DoesNotContain(AllComplexTypes(model.Root), type => type.IsAbstract);
    }

    [Fact]
    public void Simple_types_keep_restrictions_and_enumeration_labels()
    {
        var types = AllSimpleTypes(V0107.Value.Root).ToList();

        var enumerated = types.First(type => type.Enumeration.Count > 10);
        Assert.Contains(enumerated.Enumeration, value => value.Annotation is { Length: > 0 });
        Assert.Contains(types, type => type.Patterns.Count > 0);
        Assert.Contains(types, type => type.MaxLength is > 0 || type.Length is > 0);
    }

    [Fact]
    public void Root_has_fixed_schema_version_attribute_and_identity_constraints_exist()
    {
        var model = V0107.Value;
        var root = Assert.IsType<ComplexDef>(model.Root.Type.Value);

        var version = Assert.Single(root.Attributes, attribute => attribute.Name == "SchemaVersion");
        Assert.True(version.IsRequired);
        Assert.Equal("01.07", version.FixedValue);
        Assert.Contains(AllElements(model.Root), element => element.Constraints.Any(constraint => constraint.Kind == IdentityConstraintKind.Unique));
    }

    [Fact]
    public void Invalid_xsd_is_reported_with_line_numbers()
    {
        const string xsd = """
            <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema">
              <xs:element name="ExplanatoryNote" type="tMissing"/>
            </xs:schema>
            """;

        var failed = Assert.IsType<ValidationFailed>(SchemaCompiler.Compile(xsd).Value);

        Assert.Contains("Строка 2", failed.Errors!["xsd"][0]);
    }

    [Fact]
    public void Xsd_without_version_attribute_is_rejected()
    {
        const string xsd = """
            <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema">
              <xs:element name="ExplanatoryNote"><xs:complexType><xs:sequence><xs:element name="A" type="xs:string"/></xs:sequence></xs:complexType></xs:element>
            </xs:schema>
            """;

        var failed = Assert.IsType<ValidationFailed>(SchemaCompiler.Compile(xsd).Value);

        Assert.Contains("SchemaVersion", failed.Errors!["xsd"][0]);
    }

    private static IEnumerable<Particle> Flatten(Particle particle) => particle.Value switch
    {
        SequenceParticle sequence => [particle, .. sequence.Items.SelectMany(Flatten)],
        ChoiceParticle => [particle],
        _ => [particle],
    };

    private static IEnumerable<ElementDef> AllElements(ElementDef root)
    {
        var seen = new HashSet<ComplexDef>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<ElementDef>([root]);

        while (stack.TryPop(out var element))
        {
            yield return element;

            if (element.Type.Value is ComplexDef complex && seen.Add(complex))
            {
                foreach (var child in complex.Children)
                {
                    stack.Push(child);
                }
            }
        }
    }

    private static IEnumerable<ComplexDef> AllComplexTypes(ElementDef root) =>
        AllElements(root).Select(element => element.Type.Value).OfType<ComplexDef>().Distinct(ReferenceEqualityComparer.Instance).Cast<ComplexDef>();

    private static IEnumerable<SimpleTypeDef> AllSimpleTypes(ElementDef root) =>
        AllElements(root).Select(element => element.Type.Value).OfType<SimpleTypeDef>().Distinct();
}
