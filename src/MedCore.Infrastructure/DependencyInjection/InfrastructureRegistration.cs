using MedCore.Application.Abstractions;
using MedCore.Application.Repositories;
using MedCore.Infrastructure.Caching;
using MedCore.Infrastructure.Messaging;
using MedCore.Infrastructure.Pdf;
using MedCore.Infrastructure.Persistence;
using MedCore.Infrastructure.Security;
using MedCore.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MedCore.Infrastructure.DependencyInjection;

public static class InfrastructureRegistration
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default")
            ?? configuration["Database:ConnectionString"]
            ?? throw new InvalidOperationException("No database connection string configured (ConnectionStrings:Default).");

        // SQL Server is the production target. The public demo runs on SQLite
        // because no free host gives a SQL Server instance enough memory; the
        // choice is made by configuration so the same build serves both.
        var provider = configuration["Database:Provider"] ?? "SqlServer";

        services.AddDbContext<MedCoreDbContext>(options =>
        {
            if (string.Equals(provider, "Sqlite", StringComparison.OrdinalIgnoreCase))
            {
                options.UseSqlite(connectionString);
                return;
            }

            options.UseSqlServer(connectionString, sql =>
            {
                sql.EnableRetryOnFailure(3);
                sql.MigrationsAssembly(typeof(MedCoreDbContext).Assembly.FullName);
            });
        });

        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IDbExceptionTranslator, DbExceptionTranslator>();

        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IHospitalRepository, HospitalRepository>();
        services.AddScoped<IDepartmentRepository, DepartmentRepository>();
        services.AddScoped<IRoomRepository, RoomRepository>();
        services.AddScoped<IDoctorRepository, DoctorRepository>();
        services.AddScoped<IPatientRepository, PatientRepository>();
        services.AddScoped<IAppointmentRepository, AppointmentRepository>();
        services.AddScoped<IMedicalRecordRepository, MedicalRecordRepository>();
        services.AddScoped<IPrescriptionRepository, PrescriptionRepository>();
        services.AddScoped<IMedicineRepository, MedicineRepository>();
        services.AddScoped<ILabTestRepository, LabTestRepository>();
        services.AddScoped<ILabOrderRepository, LabOrderRepository>();
        services.AddScoped<ILabResultRepository, LabResultRepository>();
        services.AddScoped<IInvoiceRepository, InvoiceRepository>();
        services.AddScoped<IPaymentRepository, PaymentRepository>();
        services.AddScoped<INotificationRepository, NotificationRepository>();
        services.AddScoped<IAuditLogRepository, AuditLogRepository>();
        services.AddScoped<IOtpRepository, OtpRepository>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();

        services.AddSingleton<IPasswordHasher, BcryptPasswordHasher>();
        services.AddSingleton<ITokenService, JwtTokenService>();
        services.AddSingleton<IOtpGenerator, OtpGenerator>();
        services.AddSingleton<IPrescriptionPdfGenerator, PrescriptionPdfGenerator>();

        services.AddHttpClient();
        services.AddScoped<IEmailSender, EmailSender>();
        services.AddScoped<ISmsSender, SmsSender>();
        services.AddScoped<IFileStorage, LocalFileStorage>();

        var redis = configuration["Redis:Configuration"];
        if (string.IsNullOrWhiteSpace(redis))
            services.AddDistributedMemoryCache();
        else
            services.AddStackExchangeRedisCache(options =>
            {
                options.Configuration = redis;
                options.InstanceName = "medcore:";
            });

        services.AddScoped<ICacheService, CacheService>();

        return services;
    }
}
