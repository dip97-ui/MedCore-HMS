using MedCore.Application.Services;
using Microsoft.Extensions.DependencyInjection;

namespace MedCore.Application.DependencyInjection;

public static class ApplicationRegistration
{
    /// <summary>Registers the use-case services. All of them are scoped: they hold repositories.</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<AuthService>();
        services.AddScoped<StaffService>();
        services.AddScoped<HospitalService>();
        services.AddScoped<DepartmentService>();
        services.AddScoped<DoctorService>();
        services.AddScoped<PatientService>();
        services.AddScoped<AppointmentService>();
        services.AddScoped<MedicalRecordService>();
        services.AddScoped<PrescriptionService>();
        services.AddScoped<PharmacyService>();
        services.AddScoped<LabService>();
        services.AddScoped<BillingService>();
        services.AddScoped<NotificationService>();
        services.AddScoped<AnalyticsService>();
        return services;
    }
}
