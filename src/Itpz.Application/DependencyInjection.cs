using System.Globalization;
using System.Reflection;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Itpz.Application.Common.Audit;
using Itpz.Application.Common.Auth;
using Itpz.Application.Common.Messaging;
using Itpz.Application.Common.Validation;
using Itpz.Application.Common.Schemas;
using Itpz.Application.Features.Auth;
using Itpz.Application.Features.Checks;
using Itpz.Application.Features.Content;
using Itpz.Application.Features.Files;
using Itpz.Application.Features.Schemas;
using Itpz.Application.Features.Workspaces;

namespace Itpz.Application;

public static class DependencyInjection
{
    private static readonly Assembly Assembly = typeof(DependencyInjection).Assembly;

    public static IServiceCollection AddApplication(this IServiceCollection services, IConfiguration configuration)
    {
        // Стандартные сообщения FluentValidation - на русском.
        ValidatorOptions.Global.LanguageManager.Culture = CultureInfo.GetCultureInfo("ru");
        services.AddValidatorsFromAssembly(Assembly, ServiceLifetime.Singleton, includeInternalTypes: true);

        services.AddValidatedOptions<AuthOptions>(configuration, AuthOptions.Section);
        services.AddSingleton(TimeProvider.System);

        // Сервисы слоя приложения.
        services.AddScoped<AuditLog>();
        services.AddScoped<AuthSessionIssuer>();
        services.AddSingleton<SchemaCatalog>();
        services.AddSingleton<XslCatalog>();
        services.AddScoped<WorkspaceAccess>();
        services.AddScoped<WorkspaceLoader>();
        services.AddScoped<CheckRunner>();
        services.AddScoped<FileStore>();
        services.AddScoped<NoteWriter>();
        services.AddScoped<Features.Upgrades.UpgradeService>();
        services.AddSingleton<SchemaVersionImporter>();

        // Обработчики команд и запросов регистрируются как есть: endpoint получает свой обработчик напрямую.
        foreach (var handler in HandlerTypes())
        {
            services.AddScoped(handler);
        }

        foreach (var endpoint in Assembly.GetTypes().Where(type => type is { IsAbstract: false, IsInterface: false } && type.IsAssignableTo(typeof(IEndpoint))))
        {
            services.AddSingleton(typeof(IEndpoint), endpoint);
        }

        return services;
    }

    /// <summary>Подключает endpoint'ы всех срезов под префиксом /api.</summary>
    public static IEndpointRouteBuilder MapApplicationEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api");

        foreach (var endpoint in app.ServiceProvider.GetServices<IEndpoint>())
        {
            endpoint.Map(api);
        }

        return app;
    }

    internal static IEnumerable<Type> HandlerTypes() => Assembly.GetTypes().Where(type =>
        type is { IsAbstract: false, IsInterface: false } &&
        type.GetInterfaces().Any(contract => contract.IsGenericType &&
            (contract.GetGenericTypeDefinition() == typeof(ICommandHandler<,,>) || contract.GetGenericTypeDefinition() == typeof(IQueryHandler<,,>))));
}
