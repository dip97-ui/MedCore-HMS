using MedCore.Application.Abstractions;
using MedCore.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;

namespace MedCore.Infrastructure.Persistence;

/// <summary>
/// Lets `dotnet ef migrations add` build the model without booting the API.
/// </summary>
public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<MedCoreDbContext>
{
    public MedCoreDbContext CreateDbContext(string[] args)
    {
        var configuration = new ConfigurationBuilder()
            .AddJsonFile("appsettings.json", optional: true)
            .AddJsonFile("appsettings.Development.json", optional: true)
            .AddEnvironmentVariables()
            .Build();

        var connectionString = configuration.GetConnectionString("Default")
            ?? "Server=localhost;Database=MedCore;User Id=sa;Password=Your_password123;TrustServerCertificate=True";

        var options = new DbContextOptionsBuilder<MedCoreDbContext>()
            .UseSqlServer(connectionString, sql => sql.MigrationsAssembly(typeof(MedCoreDbContext).Assembly.FullName))
            .Options;

        return new MedCoreDbContext(options, new DesignTimeCurrentUser());
    }

    private sealed class DesignTimeCurrentUser : ICurrentUser
    {
        public Guid? UserId => null;
        public Role? Role => null;
        public Guid? HospitalId => null;
        public string? Email => null;
        public string? FullName => null;
        public string? IpAddress => null;
        public string? UserAgent => null;
        public string? DeviceId => null;
        public bool IsAuthenticated => false;
        public bool IsSuperAdmin => false;
        public Guid RequireUserId() => throw new InvalidOperationException("No user at design time.");
        public Guid RequireHospitalId() => throw new InvalidOperationException("No hospital at design time.");
    }
}
