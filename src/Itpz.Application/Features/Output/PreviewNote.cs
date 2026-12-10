using System.Text.RegularExpressions;
using System.Xml;
using Itpz.Application.Common.Http;
using Itpz.Application.Common.Messaging;
using Itpz.Application.Common.Results;
using Itpz.Application.Common.Schemas;
using Itpz.Application.Features.Workspaces;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Itpz.Application.Features.Output;

public sealed record PreviewNoteQuery(Guid WorkspaceId);

/// <summary>Записка в человекочитаемом виде: XSL-шаблон версии формата, применённый к XML.</summary>
public sealed class PreviewNoteHandler(WorkspaceAccess access, XslCatalog templates) : IQueryHandler<PreviewNoteQuery, HtmlPage, Error>
{
    public async Task<Result<HtmlPage, Error>> Handle(PreviewNoteQuery query, CancellationToken cancellationToken)
    {
        if ((await access.FindAsync(query.WorkspaceId, WorkspaceAccessLevel.Read, cancellationToken, withNote: true)).Failed(out var project, out Result<HtmlPage, Error> failure))
        {
            return failure;
        }

        var transform = await templates.GetAsync(project.SchemaVersionId, cancellationToken)
            ?? throw new InvalidOperationException($"Нет версии формата {project.SchemaVersionId}");

        using var input = XmlReader.Create(new StringReader(project.Note.Content), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        using var output = new StringWriter();
        using (var writer = XmlWriter.Create(output, transform.OutputSettings))
        {
            transform.Transform(input, arguments: null, writer);
        }

        return new HtmlPage(AsOnPortal(output.ToString()));
    }

    /// <summary>
    /// Базовые стили страницы просмотра портала Главгосэкспертизы, поверх которых там показывается записка:
    /// сброс отступов, межстрочный интервал 1 в таблицах и 24px у абзацев. Идут до стилей шаблона, как на портале.
    /// </summary>
    private const string PortalStyle = "<style>*{box-sizing:border-box;line-height:1;margin:0;padding:0}html,body{font-weight:400;line-height:24px}p{line-height:24px}ul{list-style:none}</style>";

    /// <summary>
    /// Записка в том виде, в каком её показывает портал: в стандартном режиме браузера и с его базовыми стилями.
    /// Шаблоны Минстроя не выводят &lt;!DOCTYPE&gt;: без него браузер включает режим совместимости, где, например,
    /// стиль .title срабатывает и на class="Title".
    /// </summary>
    internal static string AsOnPortal(string html)
    {
        var head = Regex.Match(html, "<head[^>]*>", RegexOptions.IgnoreCase);
        html = head.Success ? html.Insert(head.Index + head.Length, PortalStyle) : PortalStyle + html;

        return html.TrimStart().StartsWith("<!DOCTYPE", StringComparison.OrdinalIgnoreCase) ? html : "<!DOCTYPE html>\n" + html;
    }
}

internal sealed class PreviewNoteEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapGet("/workspaces/{id:guid}/preview", (Guid id, PreviewNoteHandler handler, CancellationToken cancellationToken) =>
            handler.Handle(new PreviewNoteQuery(id), cancellationToken).ToPage())
        .RequireAuthorization()
        .WithTags("Выдача")
        .WithSummary("Просмотр записки")
        .WithDescription("HTML по XSL-шаблону версии формата. Страница изолирована политикой CSP: без скриптов и внешних загрузок.");
}
