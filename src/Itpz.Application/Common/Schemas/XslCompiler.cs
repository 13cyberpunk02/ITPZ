using System.Xml;
using System.Xml.Xsl;
using Itpz.Application.Common.Results;

namespace Itpz.Application.Common.Schemas;

/// <summary>Компиляция XSLT для просмотра записки. Скрипты, document() и внешние файлы запрещены.</summary>
public static class XslCompiler
{
    public static Result<XslCompiledTransform, Error> Compile(string xsl)
    {
        var transform = new XslCompiledTransform();

        try
        {
            using var reader = XmlReader.Create(new StringReader(xsl), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            transform.Load(reader, XsltSettings.Default, stylesheetResolver: null);

            return transform;
        }
        catch (XsltException exception)
        {
            return ValidationFailed.For("xsl", exception.LineNumber > 0 ? $"Строка {exception.LineNumber}: {exception.Message}" : exception.Message);
        }
        catch (XmlException exception)
        {
            return ValidationFailed.For("xsl", $"Файл не является правильным XML (строка {exception.LineNumber}): {exception.Message}");
        }
    }
}
