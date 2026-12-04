using Itpz.Application.Common.Results;
using Itpz.Application.Common.Schemas;
using Itpz.Domain.Entities;

namespace Itpz.Application.Features.Schemas;

/// <summary>Проверка пары XSD + XSL и создание версии схемы (без сохранения). Используется при загрузке и при первом запуске.</summary>
public sealed class SchemaVersionImporter(TimeProvider time)
{
    public Result<SchemaVersion, Error> Create(string xsd, string xsl)
    {
        var compiled = SchemaCompiler.Compile(xsd);

        if (compiled is not SchemaModel model)
        {
            return compiled switch
            {
                Error error => error,
                ValidationFailed failed => failed,
                _ => throw new InvalidOperationException(),
            };
        }

        if (XslCompiler.Compile(xsl) is ValidationFailed xslFailed)
        {
            return xslFailed;
        }

        var (major, minor) = SchemaCompiler.ParseVersion(model.Version);

        return new SchemaVersion
        {
            Major = major,
            Minor = minor,
            Xsd = xsd,
            Xsl = xsl,
            AddedAt = time.GetUtcNow(),
        };
    }
}
