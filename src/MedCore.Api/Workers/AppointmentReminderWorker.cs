using MedCore.Application.Abstractions;
using MedCore.Application.Repositories;
using MedCore.Domain;
using MedCore.Domain.Entities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MedCore.Api.Workers;

/// <summary>
/// Sends the 24 hour and 1 hour appointment reminders from the PRD. Runs on a
/// short cadence and looks at a narrow window, so a restart never double-sends a
/// reminder and a missed cycle is picked up on the next pass.
/// </summary>
public class AppointmentReminderWorker(IServiceScopeFactory scopeFactory, ILogger<AppointmentReminderWorker> logger)
    : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Appointment reminder pass failed");
            }

            try
            {
                await Task.Delay(Interval, stoppingToken);
            }
            catch (TaskCanceledException)
            {
                return;
            }
        }
    }

    private async Task RunOnceAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var appointments = scope.ServiceProvider.GetRequiredService<IAppointmentRepository>();
        var notifications = scope.ServiceProvider.GetRequiredService<Application.Services.NotificationService>();
        var clock = scope.ServiceProvider.GetRequiredService<IClock>();

        var now = clock.UtcNow;
        foreach (var lead in new[] { TimeSpan.FromHours(24), TimeSpan.FromHours(1) })
        {
            var due = await appointments.ListDueForReminderAsync(now.Add(lead), now.Add(lead).Add(Interval), ct);
            foreach (var appointment in due)
            {
                await notifications.NotifyAsync(
                    appointment.Patient.UserId, appointment.HospitalId, NotificationType.AppointmentReminder,
                    "Appointment reminder",
                    $"Your appointment with Dr. {appointment.Doctor.User.LastName} is on {appointment.ScheduledStart:dd MMM, h:mm tt}.",
                    "Appointment", appointment.Id.ToString(),
                    sendEmail: true, sendSms: lead == TimeSpan.FromHours(1), ct: ct);
            }
        }
    }
}
