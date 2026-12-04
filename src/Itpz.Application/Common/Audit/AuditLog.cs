using Itpz.Application.Common.Abstractions;
using Itpz.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Itpz.Application.Common.Audit;

/// <summary>Запись в журнал событий. Сохраняется вместе с изменениями обработчика (SaveChanges вызывает обработчик).</summary>
public sealed class AuditLog(IAppDbContext db, ICurrentUser currentUser, TimeProvider time)
{
    /// <param name="actor">Кто выполнил действие, если это не текущий пользователь (например, при входе).</param>
    /// <param name="actorName">Имя для журнала, если пользователя нет (неудачный вход с неизвестным логином).</param>
    public void Write(AuditEventType type, string title, string? entity = null, string? details = null, User? actor = null, Dictionary<string, string>? properties = null, string? actorName = null)
    {
        db.AuditEvents.Add(new AuditEvent
        {
            OccurredAt = time.GetUtcNow(),
            Type = type,
            UserId = actor?.Id ?? (currentUser.IsAuthenticated ? currentUser.Id : null),
            UserName = actor?.FullName ?? actorName ?? (currentUser.IsAuthenticated ? currentUser.Name : "Система"),
            Title = title,
            Entity = entity,
            Details = details,
            Properties = properties ?? [],
        });
    }

    /// <summary>
    /// Запись о частом действии (сохранение раздела записки): повтор того же действия тем же пользователем
    /// в течение <paramref name="window"/> не добавляет новую строку, чтобы журнал не тонул в автосохранениях.
    /// </summary>
    public async Task WriteOnceAsync(AuditEventType type, string title, string entity, string? details, TimeSpan window, CancellationToken cancellationToken)
    {
        if (currentUser.IsAuthenticated)
        {
            var userId = currentUser.Id;
            var since = time.GetUtcNow() - window;
            var repeated = await db.AuditEvents.AnyAsync(
                auditEvent => auditEvent.UserId == userId && auditEvent.Type == type && auditEvent.Title == title &&
                              auditEvent.Entity == entity && auditEvent.Details == details && auditEvent.OccurredAt >= since,
                cancellationToken);

            if (repeated)
            {
                return;
            }
        }

        Write(type, title, entity, details);
    }
}
