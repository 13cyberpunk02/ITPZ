using Itpz.Domain.Entities;

namespace Itpz.Application.Common.Abstractions;

/// <summary>Выпуск JWT access-токена.</summary>
public interface IAccessTokenIssuer
{
    (string Token, DateTimeOffset ExpiresAt) Issue(User user);
}
