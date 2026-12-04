using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Itpz.Application.Common.Auth;
using Itpz.Application.Features.Auth;
using Itpz.Domain.Entities;

namespace Itpz.Infrastructure.Auth;

internal static class AuthenticationSetup
{
    public static IServiceCollection AddJwtCookieAuthentication(this IServiceCollection services)
    {
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();

        // Параметры проверки берутся из AuthOptions после их валидации.
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<AuthOptions>, TimeProvider>((bearer, auth, time) =>
            {
                var settings = auth.Value;
                bearer.MapInboundClaims = false;
                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = settings.Issuer,
                    ValidAudience = settings.Audience,
                    IssuerSigningKey = JwtAccessTokenIssuer.SigningKey(settings),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    NameClaimType = JwtClaims.Name,
                    RoleClaimType = JwtClaims.Role,
                    ClockSkew = TimeSpan.FromSeconds(30),

                    // Срок действия проверяется по тем же часам, по которым токен выпущен.
                    LifetimeValidator = (notBefore, expires, _, parameters) =>
                    {
                        var now = time.GetUtcNow().UtcDateTime;

                        return (notBefore is null || notBefore.Value <= now + parameters.ClockSkew)
                            && (expires is null || expires.Value > now - parameters.ClockSkew);
                    },
                };
                bearer.Events = new JwtBearerEvents
                {
                    // Токен только из HttpOnly-cookie: заголовок Authorization не принимается.
                    OnMessageReceived = context =>
                    {
                        var token = context.Request.Cookies[AuthCookies.Access];

                        // Без cookie запрос анонимный: иначе обработчик взял бы токен из заголовка.
                        if (string.IsNullOrEmpty(token))
                        {
                            context.NoResult();
                        }
                        else
                        {
                            context.Token = token;
                        }

                        return Task.CompletedTask;
                    },
                };
            });

        services.AddAuthorizationBuilder()
            .AddPolicy(Policies.Admin, policy => policy.RequireAuthenticatedUser().RequireRole(nameof(UserRole.Admin)));

        return services;
    }
}
