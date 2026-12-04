using System.Globalization;
using System.Text;
using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Auth;
using Itpz.Application.Common.Http;
using Itpz.Application.Common.Messaging;
using Itpz.Application.Common.Results;
using Itpz.Domain.Entities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Itpz.Application.Features.Journal;

/// <param name="Offset">Смещение часового пояса пользователя в минутах (как getTimezoneOffset в браузере) - время в файле местное.</param>
public sealed record ExportJournalQuery(
    string? Search = null,
    Guid? UserId = null,
    AuditEventType[]? Type = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    int Offset = 0) : IJournalFilter;

/// <summary>Выгрузка журнала в CSV для Excel (UTF-8 с BOM, разделитель - точка с запятой).</summary>
public sealed class ExportJournalHandler(IAppDbContext db, TimeProvider time) : IQueryHandler<ExportJournalQuery, GeneratedDownload, Error>
{
    public const int MaxRows = 100_000;

    public Task<Result<GeneratedDownload, Error>> Handle(ExportJournalQuery query, CancellationToken cancellationToken)
    {
        var offset = TimeSpan.FromMinutes(-Math.Clamp(query.Offset, -14 * 60, 14 * 60));
        var name = $"journal-{time.GetUtcNow().ToOffset(offset):yyyy-MM-dd-HHmm}.csv";

        Result<GeneratedDownload, Error> download = new GeneratedDownload(name, "text/csv; charset=utf-8", async (output, token) =>
        {
            // Перевод строки CRLF - как ждёт Excel, на любой ОС сервера.
            await using var writer = new StreamWriter(output, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), bufferSize: 64 * 1024, leaveOpen: true) { NewLine = "\r\n" };
            await writer.WriteLineAsync("Дата и время;Пользователь;Действие;Объект;Подробности");

            var rows = db.AuditEvents.AsNoTracking().Apply(query).Take(MaxRows).AsAsyncEnumerable();

            await foreach (var row in rows.WithCancellation(token))
            {
                await writer.WriteLineAsync(string.Join(';',
                    row.OccurredAt.ToOffset(offset).ToString("dd.MM.yyyy HH:mm:ss", CultureInfo.InvariantCulture),
                    Cell(row.UserName),
                    Cell(row.Title),
                    Cell(row.Entity),
                    Cell(row.Details)));
            }
        });

        return Task.FromResult(download);
    }

    private static string Cell(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        // Значения, с которых Excel начинает формулу, экранируются апострофом.
        if (value[0] is '=' or '+' or '-' or '@')
        {
            value = "'" + value;
        }

        return value.IndexOfAny([';', '"', '\n', '\r']) >= 0 || value != value.Trim()
            ? $"\"{value.Replace("\"", "\"\"")}\""
            : value;
    }
}

internal sealed class ExportJournalEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapGet("/journal/export", ([AsParameters] ExportJournalQuery query, ExportJournalHandler handler, CancellationToken cancellationToken) =>
            handler.Handle(query, cancellationToken).ToFile(cancellationToken))
        .RequireAuthorization(Policies.Admin)
        .WithTags("Журнал")
        .WithSummary("Выгрузка журнала в CSV");
}
