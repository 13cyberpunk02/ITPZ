using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Itpz.Application.Common.Abstractions;
using Itpz.Application.Features.Schemas;
using Itpz.Infrastructure.Schemas;
using Itpz.Domain.Entities;

namespace Itpz.Infrastructure.Persistence;

/// <summary>Миграции, первый администратор и встроенные версии схемы при запуске.</summary>
public static class DatabaseInitializer
{
    public static async Task InitializeAsync(IServiceProvider services, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        var configuration = provider.GetRequiredService<IConfiguration>();
        var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(DatabaseInitializer));
        var db = provider.GetRequiredService<AppDbContext>();

        if (configuration.GetValue("Database:MigrateOnStartup", true))
        {
            await db.Database.MigrateAsync(cancellationToken);
        }

        await SeedAdministratorAsync(db, provider, configuration, logger, cancellationToken);
        await SeedSchemasAsync(db, provider.GetRequiredService<SchemaVersionImporter>(), logger, cancellationToken);
    }

    /// <summary>При первом запуске (версий нет) - встроенные версии 01.03-01.07. Удалённые позже администратором не возвращаются.</summary>
    private static async Task SeedSchemasAsync(AppDbContext db, SchemaVersionImporter importer, ILogger logger, CancellationToken cancellationToken)
    {
        if (await db.SchemaVersions.AnyAsync(cancellationToken))
        {
            return;
        }

        foreach (var files in BuiltInSchemas.All())
        {
            if (importer.Create(files.Xsd, files.Xsl) is not SchemaVersion version)
            {
                throw new InvalidOperationException($"Встроенная схема {files.Name} не прошла проверку");
            }

            db.SchemaVersions.Add(version);
            logger.LogInformation("Добавлена встроенная версия схемы {Version}", version.Name);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Если пользователей нет - создаётся администратор из настроек Seed:AdminLogin / Seed:AdminPassword.</summary>
    private static async Task SeedAdministratorAsync(AppDbContext db, IServiceProvider provider, IConfiguration configuration, ILogger logger, CancellationToken cancellationToken)
    {
        if (await db.Users.AnyAsync(cancellationToken))
        {
            return;
        }

        var login = configuration["Seed:AdminLogin"];
        var password = configuration["Seed:AdminPassword"];

        if (string.IsNullOrWhiteSpace(login) || string.IsNullOrWhiteSpace(password))
        {
            logger.LogWarning("В базе нет пользователей, а Seed:AdminLogin / Seed:AdminPassword не заданы - войти будет некому");

            return;
        }

        db.Users.Add(new User
        {
            Login = User.NormalizeLogin(login),
            PasswordHash = provider.GetRequiredService<IPasswordHasher>().Hash(password),
            LastName = "Администратор",
            FirstName = "Системный",
            Role = UserRole.Admin,
            CreatedAt = provider.GetRequiredService<TimeProvider>().GetUtcNow(),
        });
        await db.SaveChangesAsync(cancellationToken);
        logger.LogWarning("Создан администратор {Login}. Смените пароль после первого входа", login);
    }
}
