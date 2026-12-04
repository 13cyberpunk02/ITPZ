using Itpz.Application.Common.Abstractions;
using Itpz.Domain.Entities;

namespace Itpz.Application.Common.Audit;

/// <summary>Запись в журнал событий. Сохраняется вместе с изменениями обработчика (SaveChanges вызывает обработчик).</summary>
public sealed class AuditLog(IAppDbContext db, ICurrentUser currentUser, TimeProvider time)
{
    /// <param name="actor">Кто выполнил действие, если это не текущий пользователь (например, при входе).</param>
    public void Write(AuditEventType type, string title, string? entity = null, string? details = null, User? actor = null, Dictionary<string, string>? properties = null)
    {
        db.AuditEvents.Add(new AuditEvent
        {
            OccurredAt = time.GetUtcNow(),
            Type = type,
            UserId = actor?.Id ?? (currentUser.IsAuthenticated ? currentUser.Id : null),
            UserName = actor?.FullName ?? (currentUser.IsAuthenticated ? currentUser.Name : "Система"),
            Title = title,
            Entity = entity,
            Details = details,
            Properties = properties ?? [],
        });
    }
}
