using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Testcontainers.PostgreSql;

namespace Itpz.Tests.Infrastructure;

/// <summary>API на настоящем PostgreSQL в контейнере; время подменяемое.</summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string AdminLogin = "admin";
    public const string AdminPassword = "Admin12345";

    private readonly PostgreSqlContainer database = new PostgreSqlBuilder("postgres:17-alpine").Build();

    public FakeTimeProvider Time { get; } = new(DateTimeOffset.UtcNow);

    public async ValueTask InitializeAsync() => await database.StartAsync();

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await database.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Database", database.GetConnectionString());
        builder.UseSetting("Auth:SigningKey", "test-signing-key-0123456789-0123456789");
        builder.UseSetting("Auth:LoginAttemptsPerMinute", "10000");
        builder.UseSetting("Seed:AdminLogin", AdminLogin);
        builder.UseSetting("Seed:AdminPassword", AdminPassword);
        builder.UseSetting("Api:Docs", "true");
        builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(Time));
    }

    /// <summary>Клиент с собственными cookie (отдельный «браузер»). HTTPS - чтобы работали Secure-cookie.</summary>
    public HttpClient Browser() => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        HandleCookies = true,
        AllowAutoRedirect = false,
    });

    /// <summary>Клиент без автоматических cookie - для ручной подстановки заголовка Cookie.</summary>
    public HttpClient Raw() => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        HandleCookies = false,
        AllowAutoRedirect = false,
    });
}
