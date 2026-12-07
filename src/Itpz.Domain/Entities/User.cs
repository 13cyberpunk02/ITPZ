namespace Itpz.Domain.Entities;

/// <summary>Пользователь системы.</summary>
public sealed class User
{
    public Guid Id { get; init; } = Guid.CreateVersion7();

    /// <summary>Логин в нижнем регистре, уникальный.</summary>
    public required string Login { get; set; }

    public required string PasswordHash { get; set; }

    public required string LastName { get; set; }

    public required string FirstName { get; set; }

    public string? MiddleName { get; set; }

    public string? Email { get; set; }

    public string? Phone { get; set; }

    public UserRole Role { get; set; } = UserRole.User;

    /// <summary>Заблокированный пользователь не может войти, его сессии отзываются.</summary>
    public bool IsActive { get; set; } = true;

    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>Вид записки, выбранный в настройках.</summary>
    public NoteView NoteView { get; set; } = NoteView.Document;

    /// <summary>Изменения полей сохраняются сами, без кнопки.</summary>
    public bool AutoSave { get; set; } = true;

    public ICollection<RefreshToken> RefreshTokens { get; } = [];

    /// <summary>«Фамилия Имя Отчество».</summary>
    public string FullName => string.Join(' ', new[] { LastName, FirstName, MiddleName }.Where(part => !string.IsNullOrWhiteSpace(part)));

    public static string NormalizeLogin(string login) => login.Trim().ToLowerInvariant();
}
