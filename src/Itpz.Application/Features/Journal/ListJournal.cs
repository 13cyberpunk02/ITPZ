using System.Linq.Expressions;
using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Auth;
using Itpz.Application.Common.Http;
using Itpz.Application.Common.Messaging;
using Itpz.Application.Common.Paging;
using Itpz.Application.Common.Results;
using Itpz.Domain.Entities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Itpz.Application.Features.Journal;

public sealed record JournalEntryResponse(
    long Id,
    DateTimeOffset OccurredAt,
    AuditEventType Type,
    Guid? UserId,
    string UserName,
    string Title,
    string? Entity,
    string? Details)
{
    public static readonly Expression<Func<AuditEvent, JournalEntryResponse>> Projection = auditEvent =>
        new JournalEntryResponse(auditEvent.Id, auditEvent.OccurredAt, auditEvent.Type, auditEvent.UserId, auditEvent.UserName, auditEvent.Title, auditEvent.Entity, auditEvent.Details);
}

public sealed record ListJournalQuery(
    string? Search = null,
    Guid? UserId = null,
    AuditEventType[]? Type = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    int Page = 1,
    int PageSize = 50) : IJournalFilter;

/// <summary>Журнал действий пользователей, новые записи сверху.</summary>
public sealed class ListJournalHandler(IAppDbContext db) : IQueryHandler<ListJournalQuery, Paged<JournalEntryResponse>, Error>
{
    public async Task<Result<Paged<JournalEntryResponse>, Error>> Handle(ListJournalQuery query, CancellationToken cancellationToken) =>
        await db.AuditEvents
            .Apply(query)
            .Select(JournalEntryResponse.Projection)
            .ToPagedAsync(query.Page, query.PageSize, cancellationToken);
}

internal sealed class ListJournalEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapGet("/journal", ([AsParameters] ListJournalQuery query, ListJournalHandler handler, CancellationToken cancellationToken) =>
            handler.Handle(query, cancellationToken).ToHttp())
        .RequireAuthorization(Policies.Admin)
        .WithTags("Журнал")
        .WithSummary("Журнал действий пользователей");
}
