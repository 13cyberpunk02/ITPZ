using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Testcontainers.PostgreSql;

namespace Itpz.Tests.Infrastructure;

/// <summary>API на настоящих PostgreSQL и SeaweedFS в контейнерах; время подменяемое.</summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string AdminLogin = "admin";
    public const string AdminPassword = "Admin12345";

    private const int S3Port = 8333;

    /// <summary>Одно хранилище на все тесты (запуск SeaweedFS - несколько секунд); у каждой фабрики свой бакет.</summary>
    private static readonly Lazy<Task<IContainer>> Storage = new(async () =>
    {
        var container = new ContainerBuilder("chrislusf/seaweedfs:latest")
            .WithCommand("server", "-dir=/data", "-s3", $"-s3.port={S3Port}")
            .WithPortBinding(S3Port, assignRandomHostPort: true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilInternalTcpPortIsAvailable(S3Port))
            .Build();
        await container.StartAsync();

        return container;
    });

    private readonly PostgreSqlContainer database = new PostgreSqlBuilder("postgres:17-alpine").Build();

    private string storageUrl = string.Empty;

    public string Bucket { get; } = $"test-{Guid.NewGuid():N}"[..30];

    public FakeTimeProvider Time { get; } = new(DateTimeOffset.UtcNow);

    public async ValueTask InitializeAsync()
    {
        var storage = Storage.Value;
        await database.StartAsync();
        var container = await storage;
        storageUrl = $"http://{container.Hostname}:{container.GetMappedPublicPort(S3Port)}";
    }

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
        builder.UseSetting("Storage:ServiceUrl", storageUrl);
        builder.UseSetting("Storage:AccessKey", "test");
        builder.UseSetting("Storage:SecretKey", "test");
        builder.UseSetting("Storage:Bucket", Bucket);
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
