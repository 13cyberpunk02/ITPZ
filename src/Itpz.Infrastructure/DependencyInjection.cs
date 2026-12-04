using Microsoft.EntityFrameworkCore;
using Amazon.S3;
using FluentValidation;
using Itpz.Application.Common.Validation;
using Itpz.Infrastructure.Storage;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Itpz.Application.Common.Abstractions;
using Itpz.Infrastructure.Auth;
using Itpz.Infrastructure.Background;
using Itpz.Infrastructure.Persistence;

namespace Itpz.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Database")
            ?? throw new InvalidOperationException("Не задана строка подключения ConnectionStrings:Database");

        services.AddDbContext<AppDbContext>(options => options
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations"))
            .UseSnakeCaseNamingConvention());
        services.AddScoped<IAppDbContext>(provider => provider.GetRequiredService<AppDbContext>());

        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddSingleton<IAccessTokenIssuer, JwtAccessTokenIssuer>();
        services.AddJwtCookieAuthentication();

        services.AddValidatorsFromAssemblyContaining<StorageOptionsValidator>(ServiceLifetime.Singleton, includeInternalTypes: true);
        services.AddValidatedOptions<StorageOptions>(configuration, StorageOptions.Section);
        services.AddSingleton<IAmazonS3>(provider => S3FileStorage.CreateClient(provider.GetRequiredService<IOptions<StorageOptions>>().Value));
        services.AddSingleton<S3FileStorage>();
        services.AddSingleton<IFileStorage>(provider => provider.GetRequiredService<S3FileStorage>());

        services.AddHostedService<CleanupService>();

        return services;
    }
}
