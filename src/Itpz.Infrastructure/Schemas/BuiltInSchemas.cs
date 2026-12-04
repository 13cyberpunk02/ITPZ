namespace Itpz.Infrastructure.Schemas;

/// <summary>Версии схемы, поставляемые с приложением (XSD + XSL для просмотра).</summary>
public static class BuiltInSchemas
{
    private const string Prefix = "Schemas.";

    public sealed record Files(string Name, string Xsd, string Xsl);

    public static IReadOnlyList<Files> All()
    {
        var assembly = typeof(BuiltInSchemas).Assembly;

        return
        [
            .. assembly.GetManifestResourceNames()
                .Where(name => name.StartsWith(Prefix, StringComparison.Ordinal) && name.EndsWith(".xsd", StringComparison.Ordinal))
                .Order(StringComparer.Ordinal)
                .Select(xsd => new Files(
                    xsd[Prefix.Length..^4],
                    Read(xsd),
                    Read(xsd[..^4] + ".xsl"))),
        ];

        string Read(string name)
        {
            using var stream = assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException($"Нет встроенного ресурса {name}");
            using var reader = new StreamReader(stream);

            return reader.ReadToEnd();
        }
    }
}
