using MedCore.Application.Abstractions;
using MedCore.Application.Dtos;
using MedCore.Application.Repositories;
using MedCore.Domain;
using MedCore.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace MedCore.Application.Services;

public class AnalyticsService(
    IInvoiceRepository invoices,
    IAppointmentRepository appointments,
    IPatientRepository patients,
    IDoctorRepository doctors,
    IRoomRepository rooms,
    IMedicineRepository medicines,
    ILabOrderRepository labOrders,
    IClock clock,
    ICurrentUser currentUser)
{
    public async Task<DashboardSummaryDto> SummaryAsync(Guid hospitalId, CancellationToken ct = default)
    {
        EnsureCanRead(hospitalId);

        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var dayStart = new DateTimeOffset(today.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var dayEnd = dayStart.AddDays(1);

        var appointmentsToday = await appointments.Query()
            .CountAsync(a => a.HospitalId == hospitalId && a.ScheduledStart >= dayStart && a.ScheduledStart < dayEnd, ct);

        var patientsToday = await patients.Query()
            .CountAsync(p => p.HospitalId == hospitalId && p.CreatedAt >= dayStart && p.CreatedAt < dayEnd, ct);

        var revenueToday = await invoices.Query()
            .Where(i => i.HospitalId == hospitalId && i.IssuedAt >= dayStart && i.IssuedAt < dayEnd)
            .SumAsync(i => (decimal?)i.AmountPaid, ct) ?? 0m;

        var roomRows = await rooms.Query().Where(r => r.HospitalId == hospitalId && r.IsActive).ToListAsync(ct);
        var activeDoctors = await doctors.Query().CountAsync(d => d.HospitalId == hospitalId && d.DeletedAt == null, ct);

        var lowStock = (await medicines.Query().Include(m => m.Batches)
            .Where(m => m.HospitalId == hospitalId && m.IsActive).ToListAsync(ct))
            .Count(m => m.IsLowStock);

        var pendingLab = await labOrders.Query()
            .CountAsync(o => o.HospitalId == hospitalId && o.Status == LabOrderStatus.ResultReady, ct);

        return new DashboardSummaryDto(
            revenueToday, appointmentsToday, patientsToday,
            roomRows.Sum(r => r.OccupiedBeds), roomRows.Sum(r => r.Capacity),
            activeDoctors, lowStock, pendingLab);
    }

    public async Task<AnalyticsOverviewDto> OverviewAsync(Guid hospitalId, CancellationToken ct = default)
    {
        var summary = await SummaryAsync(hospitalId, ct);
        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);

        var revenue = new List<SeriesPointDto>();
        var volume = new List<SeriesPointDto>();
        for (var offset = 6; offset >= 0; offset--)
        {
            var day = today.AddDays(-offset);
            var start = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            var end = start.AddDays(1);

            var dayRevenue = await invoices.Query()
                .Where(i => i.HospitalId == hospitalId && i.IssuedAt >= start && i.IssuedAt < end)
                .SumAsync(i => (decimal?)i.AmountPaid, ct) ?? 0m;

            var dayAppointments = await appointments.Query()
                .CountAsync(a => a.HospitalId == hospitalId && a.ScheduledStart >= start && a.ScheduledStart < end, ct);

            revenue.Add(new SeriesPointDto(day.ToString("ddd"), dayRevenue));
            volume.Add(new SeriesPointDto(day.ToString("ddd"), dayAppointments));
        }

        var departmentLoad = await appointments.Query()
            .Where(a => a.HospitalId == hospitalId && a.DepartmentId != null)
            .GroupBy(a => a.DepartmentId!.Value)
            .Select(g => new { DepartmentId = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        var departmentNames = await doctors.Query()
            .Where(d => d.HospitalId == hospitalId && d.DepartmentId != null)
            .Select(d => d.Department!.Name)
            .Distinct()
            .ToListAsync(ct);

        var loads = departmentLoad
            .Select(d => new DepartmentLoadDto(
                departmentNames.FirstOrDefault() ?? "Unassigned", d.Count, 0))
            .ToList();

        var growth = new List<SeriesPointDto>();
        for (var offset = 29; offset >= 0; offset -= 5)
        {
            var day = today.AddDays(-offset);
            var start = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            var count = await patients.Query().CountAsync(p => p.HospitalId == hospitalId && p.CreatedAt < start.AddDays(1), ct);
            growth.Add(new SeriesPointDto(day.ToString("dd MMM"), count));
        }

        return new AnalyticsOverviewDto(summary, revenue, volume, loads, growth);
    }

    private void EnsureCanRead(Guid hospitalId)
    {
        if (!currentUser.IsSuperAdmin && currentUser.HospitalId != hospitalId) throw DomainException.Forbidden();
        if (currentUser.Role is not (Role.HospitalAdmin or Role.Accountant or Role.SuperAdmin))
            throw DomainException.Forbidden("Only administrators and accountants can read analytics.");
    }
}
