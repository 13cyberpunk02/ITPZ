using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;
using Itpz.Application.Common.Abstractions;
using Itpz.Domain.Entities;
using Itpz.Infrastructure.Auth;

namespace Itpz.Api;

/// <summary>Пользователь текущего HTTP-запроса из утверждений JWT.</summary>
internal sealed class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;

    public Guid Id => Guid.TryParse(Principal?.FindFirstValue(JwtRegisteredClaimNames.Sub), out var id)
        ? id
        : throw new InvalidOperationException("Вход не выполнен: endpoint должен требовать авторизацию");

    public bool IsAdmin => Principal?.IsInRole(nameof(UserRole.Admin)) == true;

    public string Name => Principal?.FindFirstValue(JwtClaims.Name) ?? string.Empty;
}
