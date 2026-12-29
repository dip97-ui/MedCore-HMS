using MedCore.Application.Abstractions;
using MedCore.Application.Repositories;
using MedCore.Domain;
using MedCore.Domain.Entities;
using MedCore.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MedCore.Api.Workers;

/// <summary>
/// The nightly safety job: quarantine anything that expired, then warn the
/// pharmacist and the administrator about stock expiring inside 30 days.
/// </summary>
public class PharmacyExpiryWorker(IServiceScopeFactory scopeFactory, ILogger<PharmacyExpiryWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(6);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Give the API a moment to finish starting before the first pass.
        try { await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken); }
        catch (TaskCanceledException) { return; }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Pharmacy expiry pass failed");
            }

            try { await Task.Delay(Interval, stoppingToken); }
            catch (TaskCanceledException) { return; }
        }
    }

    private async Task RunOnceAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MedCoreDbContext>();
        var notifications = scope.ServiceProvider.GetRequiredService<Application.Services.NotificationService>();
        var clock = scope.ServiceProvider.GetRequiredService<IClock>();

        db.BypassTenantFilter = true;
        var hospitalIds = await db.Hospitals.Where(h => h.DeletedAt == null).Select(h => h.Id).ToListAsync(ct);
        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);

        foreach (var hospitalId in hospitalIds)
        {
            var expired = await db.MedicineBatches
                .Include(b => b.Medicine)
                .Where(b => b.Medicine.HospitalId == hospitalId && !b.Quarantined && b.ExpiryDate <= today)
                .ToListAsync(ct);

            foreach (var batch in expired)
            {
                batch.Quarantine();
                logger.LogWarning("Quarantined expired batch {BatchNo} of {Medicine}", batch.BatchNo, batch.Medicine.Name);
            }

            if (expired.Count > 0) await db.SaveChangesAsync(ct);

            var soon = await db.MedicineBatches
                .Include(b => b.Medicine)
                .Where(b => b.Medicine.HospitalId == hospitalId && !b.Quarantined && b.Quantity > 0
                            && b.ExpiryDate > today && b.ExpiryDate <= today.AddDays(30))
                .ToListAsync(ct);

            if (soon.Count > 0)
            {
                var names = string.Join(", ", soon.Take(5).Select(b => $"{b.Medicine.Name} ({b.ExpiryDate:dd MMM})"));
                foreach (var role in new[] { Role.Pharmacist, Role.HospitalAdmin })
                {
                    await notifications.NotifyRoleAsync(hospitalId, role, NotificationType.ExpiryAlert,
                        "Medicines expiring soon",
                        $"{soon.Count} batch(es) expire within 30 days: {names}.",
                        "MedicineBatch", null, ct);
                }
            }
        }
    }
}
