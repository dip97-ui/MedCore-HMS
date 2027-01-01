using System.Linq.Expressions;
using MedCore.Application.Abstractions;
using MedCore.Application.Common;
using MedCore.Application.Dtos;
using MedCore.Application.Repositories;
using MedCore.Domain;
using MedCore.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace MedCore.Application.Services;

/// <summary>
/// Reads the dashboard. Every query takes a <see cref="TenantScope"/>: a hospital
/// user sees their own hospital, and a platform administrator attached to no
/// hospital sees every hospital rolled up into a total plus the per-hospital rows
/// that make up that total. Hospital figures come from the hospital table rather
/// than from the metric queries, so a hospital with no activity still appears,
/// with zeros, instead of vanishing from the platform view.
/// </summary>
public class AnalyticsService(
    IInvoiceRepository invoices,
    IAppointmentRepository appointments,
    IPatientRepository patients,
    IDoctorRepository doctors,
    IRoomRepository rooms,
    IMedicineRepository medicines,
    ILabOrderRepository labOrders,
    IHospitalRepository hospitals,
    IDepartmentRepository departments,
    IClock clock,
    ICurrentUser currentUser)
{
    public async Task<DashboardSummaryDto> SummaryAsync(TenantScope scope, CancellationToken ct = default)
    {
        EnsureCanRead(scope);
        return Total(await RollupAsync(scope, ct));
    }

    public async Task<AnalyticsOverviewDto> OverviewAsync(TenantScope scope, CancellationToken ct = default)
    {
        EnsureCanRead(scope);

        var rows = await RollupAsync(scope, ct);
        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);

        // The series are platform-wide for a platform administrator and
        // hospital-wide for everyone else: the scope is the only difference.
        var hospitalId = scope.HospitalId;
        var revenue = new List<SeriesPointDto>();
        var volume = new List<SeriesPointDto>();
        for (var offset = 6; offset >= 0; offset--)
        {
            var day = today.AddDays(-offset);
            var start = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            var end = start.AddDays(1);

            var dayRevenue = await invoices.Query()
                .Where(i => i.IssuedAt >= start && i.IssuedAt < end
                            && (hospitalId == null || i.HospitalId == hospitalId))
                .SumAsync(i => (decimal?)i.AmountPaid, ct) ?? 0m;

            var dayAppointments = await appointments.Query()
                .CountAsync(a => a.ScheduledStart >= start && a.ScheduledStart < end
                                 && (hospitalId == null || a.HospitalId == hospitalId), ct);

            revenue.Add(new SeriesPointDto(day.ToString("ddd"), dayRevenue));
            volume.Add(new SeriesPointDto(day.ToString("ddd"), dayAppointments));
        }

        var growth = new List<SeriesPointDto>();
        for (var offset = 29; offset >= 0; offset -= 5)
        {
            var day = today.AddDays(-offset);
            var start = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            var count = await patients.Query()
                .CountAsync(p => p.CreatedAt < start.AddDays(1)
                                 && (hospitalId == null || p.HospitalId == hospitalId), ct);
            growth.Add(new SeriesPointDto(day.ToString("dd MMM"), count));
        }

        var loads = await DepartmentLoadAsync(scope, ct);
        var scopeDto = new AnalyticsScopeDto(
            scope.IsPlatform ? AnalyticsScopeDto.PlatformKind : AnalyticsScopeDto.HospitalKind,
            scope.HospitalId,
            rows.Count == 1 ? rows[0].HospitalName : null);

        return new AnalyticsOverviewDto(Total(rows), revenue, volume, loads, growth, scopeDto, rows);
    }

    /// <summary>
    /// One summary per hospital in scope. Each metric is a single grouped query
    /// rather than a query per hospital, so the platform view costs the same
    /// number of round trips as the hospital view.
    /// </summary>
    private async Task<List<HospitalSummaryDto>> RollupAsync(TenantScope scope, CancellationToken ct)
    {
        var hospitalId = scope.HospitalId;
        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var dayStart = new DateTimeOffset(today.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var dayEnd = dayStart.AddDays(1);

        var hospitalRows = await hospitals.Query()
            .Where(h => h.DeletedAt == null && (hospitalId == null || h.Id == hospitalId))
            .OrderBy(h => h.Name)
            .Select(h => new { h.Id, h.Name, h.Status })
            .ToListAsync(ct);

        var appointmentsToday = await CountByHospitalAsync(
            appointments.Query().Where(a => a.ScheduledStart >= dayStart && a.ScheduledStart < dayEnd
                                            && (hospitalId == null || a.HospitalId == hospitalId)),
            a => a.HospitalId, ct);

        var patientsToday = await CountByHospitalAsync(
            patients.Query().Where(p => p.CreatedAt >= dayStart && p.CreatedAt < dayEnd
                                        && (hospitalId == null || p.HospitalId == hospitalId)),
            p => p.HospitalId, ct);

        var revenueToday = (await invoices.Query()
                .Where(i => i.IssuedAt >= dayStart && i.IssuedAt < dayEnd
                            && (hospitalId == null || i.HospitalId == hospitalId))
                .GroupBy(i => i.HospitalId)
                .Select(g => new { HospitalId = g.Key, Total = g.Sum(i => i.AmountPaid) })
                .ToListAsync(ct))
            .ToDictionary(g => g.HospitalId, g => g.Total);

        var activeDoctors = await CountByHospitalAsync(
            doctors.Query().Where(d => d.DeletedAt == null
                                       && (hospitalId == null || d.HospitalId == hospitalId)),
            d => d.HospitalId, ct);

        var beds = (await rooms.Query()
                .Where(r => r.IsActive && (hospitalId == null || r.HospitalId == hospitalId))
                .GroupBy(r => r.HospitalId)
                .Select(g => new
                {
                    HospitalId = g.Key,
                    Occupied = g.Sum(r => r.OccupiedBeds),
                    Capacity = g.Sum(r => r.Capacity)
                })
                .ToListAsync(ct))
            .ToDictionary(r => r.HospitalId, r => (r.Occupied, r.Capacity));

        var pendingLab = await CountByHospitalAsync(
            labOrders.Query().Where(o => o.Status == LabOrderStatus.ResultReady
                                         && (hospitalId == null || o.HospitalId == hospitalId)),
            o => o.HospitalId, ct);

        // Low stock is a domain rule over the medicine's batches, so it is
        // evaluated in memory; one load of the stock covers every hospital.
        var stock = await medicines.Query()
            .Where(m => m.IsActive && (hospitalId == null || m.HospitalId == hospitalId))
            .Include(m => m.Batches)
            .ToListAsync(ct);
        var lowStock = stock.GroupBy(m => m.HospitalId).ToDictionary(g => g.Key, g => g.Count(m => m.IsLowStock));

        return hospitalRows
            .Select(h => new HospitalSummaryDto(
                h.Id,
                h.Name,
                h.Status,
                new DashboardSummaryDto(
                    revenueToday.GetValueOrDefault(h.Id),
                    appointmentsToday.GetValueOrDefault(h.Id),
                    patientsToday.GetValueOrDefault(h.Id),
                    beds.TryGetValue(h.Id, out var bed) ? bed.Occupied : 0,
                    beds.TryGetValue(h.Id, out var bedTotal) ? bedTotal.Capacity : 0,
                    activeDoctors.GetValueOrDefault(h.Id),
                    lowStock.GetValueOrDefault(h.Id),
                    pendingLab.GetValueOrDefault(h.Id))))
            .ToList();
    }

    /// <summary>
    /// Appointments and doctors per department. Departments are named from the
    /// department table and grouped by name, so the platform view sums the same
    /// department across hospitals instead of listing it once per hospital.
    /// </summary>
    private async Task<List<DepartmentLoadDto>> DepartmentLoadAsync(TenantScope scope, CancellationToken ct)
    {
        var hospitalId = scope.HospitalId;

        var departmentRows = await departments.Query()
            .Where(d => d.DeletedAt == null && (hospitalId == null || d.HospitalId == hospitalId))
            .Select(d => new { d.Id, d.Name })
            .ToListAsync(ct);

        var appointmentCounts = (await appointments.Query()
                .Where(a => a.DepartmentId != null && (hospitalId == null || a.HospitalId == hospitalId))
                .GroupBy(a => a.DepartmentId!.Value)
                .Select(g => new { DepartmentId = g.Key, Count = g.Count() })
                .ToListAsync(ct))
            .ToDictionary(g => g.DepartmentId, g => g.Count);

        var doctorCounts = (await doctors.Query()
                .Where(d => d.DeletedAt == null && d.DepartmentId != null
                            && (hospitalId == null || d.HospitalId == hospitalId))
                .GroupBy(d => d.DepartmentId!.Value)
                .Select(g => new { DepartmentId = g.Key, Count = g.Count() })
                .ToListAsync(ct))
            .ToDictionary(g => g.DepartmentId, g => g.Count);

        return departmentRows
            .Select(d => new DepartmentLoadDto(
                d.Name,
                appointmentCounts.GetValueOrDefault(d.Id),
                doctorCounts.GetValueOrDefault(d.Id)))
            .GroupBy(d => d.Department)
            .Select(g => new DepartmentLoadDto(g.Key, g.Sum(d => d.Appointments), g.Sum(d => d.Doctors)))
            .OrderByDescending(d => d.Appointments)
            .ThenBy(d => d.Department)
            .ToList();
    }

    private static DashboardSummaryDto Total(IReadOnlyList<HospitalSummaryDto> rows) =>
        new(
            rows.Sum(r => r.Summary.RevenueToday),
            rows.Sum(r => r.Summary.AppointmentsToday),
            rows.Sum(r => r.Summary.PatientsToday),
            rows.Sum(r => r.Summary.OccupiedBeds),
            rows.Sum(r => r.Summary.TotalBeds),
            rows.Sum(r => r.Summary.ActiveDoctors),
            rows.Sum(r => r.Summary.LowStockMedicines),
            rows.Sum(r => r.Summary.PendingLabApprovals));

    private static async Task<Dictionary<Guid, int>> CountByHospitalAsync<T>(
        IQueryable<T> query, Expression<Func<T, Guid>> hospital, CancellationToken ct) =>
        (await query
            .GroupBy(hospital)
            .Select(g => new { HospitalId = g.Key, Count = g.Count() })
            .ToListAsync(ct))
        .ToDictionary(g => g.HospitalId, g => g.Count);

    private void EnsureCanRead(TenantScope scope)
    {
        // A platform view is a platform administrator's view; nobody else can
        // reach it, and a hospital user can only read the hospital they belong to.
        if (scope.IsPlatform && !currentUser.IsSuperAdmin) throw DomainException.Forbidden();
        if (!scope.IsPlatform && !currentUser.IsSuperAdmin && currentUser.HospitalId != scope.HospitalId)
            throw DomainException.Forbidden();
        if (currentUser.Role is not (Role.HospitalAdmin or Role.Accountant or Role.SuperAdmin))
            throw DomainException.Forbidden("Only administrators and accountants can read analytics.");
    }
}
