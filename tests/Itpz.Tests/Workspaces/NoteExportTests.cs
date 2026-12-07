using Itpz.Application.Features.Content;

namespace Itpz.Tests.Workspaces;

/// <summary>Выгружаемая записка - ровно в том виде, в каком её сдают в экспертизу.</summary>
public sealed class NoteExportTests
{
    private const string Header =
        """<ExplanatoryNote xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xmlns:xsd="http://www.w3.org/2001/XMLSchema" xsi:noNamespaceSchemaLocation="explanatorynote-01-07.xsd" SchemaVersion="01.07">""";

    [Fact]
    public void Export_matches_the_submitted_format_byte_for_byte()
    {
        // Так записка хранится: с объявлением, без пространств имён у корня.
        var stored = """<?xml version="1.0" encoding="utf-8"?><ExplanatoryNote SchemaVersion="01.07"><ExplanatoryNoteNumber>ПЗ-1</ExplanatoryNoteNumber><IssueAuthor><Organization NOPRIZNumber="П-1"><FullName>ООО «Ромашка»</FullName></Organization></IssueAuthor></ExplanatoryNote>""";

        var expected = string.Join('\n',
            Header,
            "  <ExplanatoryNoteNumber>ПЗ-1</ExplanatoryNoteNumber>",
            "  <IssueAuthor>",
            "    <Organization NOPRIZNumber=\"П-1\">",
            "      <FullName>ООО «Ромашка»</FullName>",
            "    </Organization>",
            "  </IssueAuthor>",
            "</ExplanatoryNote>");

        Assert.Equal(expected, NoteXml.Export(stored));
    }

    [Fact]
    public void Schema_location_follows_the_schema_version_after_an_upgrade()
    {
        var stored = """<ExplanatoryNote xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xsi:noNamespaceSchemaLocation="explanatorynote-01-06.xsd" SchemaVersion="01.07"><ExplanatoryNoteNumber>ПЗ-2</ExplanatoryNoteNumber></ExplanatoryNote>""";

        Assert.StartsWith(Header, NoteXml.Export(stored));
    }
}
