using Itpz.Domain.Entities;

namespace Itpz.Application.Features.Journal;

/// <summary>Отбор записей журнала; общий для просмотра и выгрузки.</summary>
/// <param name="Search">Часть действия, объекта, подробностей или имени пользователя.</param>
/// <param name="UserId">Только действия этого пользователя.</param>
/// <param name="Type">Только события этих видов (параметр можно повторять).</param>
/// <param name="From">Не раньше этого момента.</param>
/// <param name="To">Раньше этого момента.</param>
public interface IJournalFilter
{
    string? Search { get; }
    Guid? UserId { get; }
    AuditEventType[]? Type { get; }
    DateTimeOffset? From { get; }
    DateTimeOffset? To { get; }
}

internal static class JournalQuery
{
    public static IQueryable<AuditEvent> Apply(this IQueryable<AuditEvent> events, IJournalFilter filter)
    {
        if (filter.UserId is { } userId)
        {
            events = events.Where(auditEvent => auditEvent.UserId == userId);
        }

        if (filter.Type is { Length: > 0 } types)
        {
            events = events.Where(auditEvent => types.Contains(auditEvent.Type));
        }

        if (filter.From is { } from)
        {
            var since = from.ToUniversalTime();
            events = events.Where(auditEvent => auditEvent.OccurredAt >= since);
        }

        if (filter.To is { } to)
        {
            var until = to.ToUniversalTime();
            events = events.Where(auditEvent => auditEvent.OccurredAt < until);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var search = filter.Search.Trim().ToLower();
            events = events.Where(auditEvent =>
                auditEvent.Title.ToLower().Contains(search) ||
                auditEvent.UserName.ToLower().Contains(search) ||
                (auditEvent.Entity != null && auditEvent.Entity.ToLower().Contains(search)) ||
                (auditEvent.Details != null && auditEvent.Details.ToLower().Contains(search)));
        }

        // Id растёт вместе со временем записи - порядок стабилен и при одинаковом времени.
        return events.OrderByDescending(auditEvent => auditEvent.OccurredAt).ThenByDescending(auditEvent => auditEvent.Id);
    }
}
