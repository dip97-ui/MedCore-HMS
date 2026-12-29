using MedCore.Api.Workers;
using MedCore.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace MedCore.IntegrationTests;

/// <summary>
/// Boots the real API - controllers, services, EF Core model, middleware - against
/// an in-memory SQLite database, and seeds it with the same demo dataset the
/// production seed uses. SQL Server cannot run in this build environment, so the
/// provider is swapped; everything above the provider is production code.
/// </summary>
public class MedCoreApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private bool _initialised;

    public async Task InitializeAsync()
    {
        _connection.Open();
        _ = CreateClient(); // boots the host and the SQLite context
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MedCoreDbContext>();
        await db.Database.EnsureCreatedAsync();
        await Services.SeedDemoDataAsync();
        _initialised = true;
    }

    Task IAsyncLifetime.DisposeAsync()
    {
        _connection.Dispose();
        Dispose();
        return Task.CompletedTask;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Secret"] = "integration-test-secret-0123456789abcdef0123456789",
                ["Jwt:AccessTokenSeconds"] = "900",
                ["Seed:Enabled"] = "false",
                ["Storage:OutboxPath"] = Path.Combine(Path.GetTempPath(), "medcore-tests", Guid.NewGuid().ToString("N")),
                ["Storage:UploadPath"] = Path.Combine(Path.GetTempPath(), "medcore-tests", "uploads"),
                ["Security:BcryptRounds"] = "10"
            });
        });

        builder.ConfigureServices(services =>
        {
            // EF Core 10 registers its options through IDbContextOptionsConfiguration,
            // so every descriptor that pins the SQL Server provider has to go.
            var toRemove = services.Where(d =>
                d.ServiceType == typeof(DbContextOptions<MedCoreDbContext>) ||
                d.ServiceType == typeof(DbContextOptions) ||
                d.ServiceType == typeof(MedCoreDbContext) ||
                (d.ServiceType.IsGenericType &&
                 d.ServiceType.GetGenericTypeDefinition().Name.StartsWith("IDbContextOptionsConfiguration"))).ToList();

            foreach (var descriptor in toRemove) services.Remove(descriptor);

            services.AddDbContext<MedCoreDbContext>(options => options.UseSqlite(_connection));
        });
    }

    public bool IsReady => _initialised;
}
