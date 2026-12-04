using System.Text.Json.Serialization;
using Microsoft.AspNetCore.HttpOverrides;
using System.Threading.RateLimiting;
using Scalar.AspNetCore;
using Serilog;
using Itpz.Api;
using Itpz.Application;
using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Auth;
using Itpz.Infrastructure;
using Itpz.Infrastructure.Persistence;
using Itpz.Infrastructure.Storage;

// Логгер на время запуска; после сборки хоста его заменяет логгер из настроек Serilog.
Log.Logger = new LoggerConfiguration().WriteTo.Console().CreateLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    builder.Services.AddSerilog((services, logger) => logger
        .ReadFrom.Configuration(builder.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext());

    builder.Services
        .AddApplication(builder.Configuration)
        .AddInfrastructure(builder.Configuration);

    builder.Services.AddHttpContextAccessor();
    builder.Services.AddScoped<ICurrentUser, CurrentUser>();

    builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
    builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = ProblemDetailsText.Localize);
    builder.Services.AddOpenApi(options => options.AddDocumentTransformer((document, _, _) =>
    {
        document.Info.Title = "ИТПЗ - Пояснительная записка";
        document.Info.Description = "ООО «Институт Теплоэнергетики». Подготовка пояснительных записок по XML-схемам Минстроя. Вход - HttpOnly-cookie (POST /api/session).";

        return Task.CompletedTask;
    }));

    // Настоящий адрес клиента за прокси (nginx интерфейса, при HTTPS - ещё и Caddy): без этого все входы
    // шли бы с адреса прокси, и лимит попыток был бы общим на всех. Заголовкам X-Forwarded-* верим только
    // от прокси из доверенных сетей (Proxy:TrustedNetworks; по умолчанию - сети Docker и локальный адрес).
    var trustedNetworks = builder.Configuration.GetSection("Proxy:TrustedNetworks").Get<string[]>() ?? ["127.0.0.0/8", "::1/128", "172.16.0.0/12"];
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = 2;
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();

        foreach (var network in trustedNetworks)
        {
            options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
        }
    });

    // Ограничение попыток входа с одного адреса (Auth:LoginAttemptsPerMinute, по умолчанию 10).
    var loginAttempts = builder.Configuration.GetValue("Auth:LoginAttemptsPerMinute", 10);
    builder.Services.AddRateLimiter(limiter =>
    {
        limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        limiter.AddPolicy(Policies.LoginRateLimit, context => RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = loginAttempts, Window = TimeSpan.FromMinutes(1) }));
    });

    var app = builder.Build();

    app.UseForwardedHeaders();
    app.UseSerilogRequestLogging();
    app.UseExceptionHandler();
    app.UseStatusCodePages();
    app.UseAuthentication();
    app.UseAuthorization();
    app.UseRateLimiter();

    if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("Api:Docs"))
    {
        app.MapOpenApi();
        app.MapScalarApiReference(options => options.WithTitle("ИТПЗ - Пояснительная записка"));
    }

    app.MapGet("/health", () => TypedResults.Ok("ok")).ExcludeFromDescription();
    app.MapApplicationEndpoints();

    await DatabaseInitializer.InitializeAsync(app.Services);
    await StorageInitializer.InitializeAsync(app.Services);
    await app.RunAsync();
}
catch (Exception exception) when (exception is not HostAbortedException)
{
    Log.Fatal(exception, "Приложение остановлено из-за ошибки");
}
finally
{
    await Log.CloseAndFlushAsync();
}

/// <summary>Точка входа (нужна тестам WebApplicationFactory).</summary>
public partial class Program;
