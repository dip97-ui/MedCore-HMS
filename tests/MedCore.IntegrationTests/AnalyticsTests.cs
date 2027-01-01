using System.Net;
using System.Text.Json;
using Xunit;

namespace MedCore.IntegrationTests;

/// <summary>
/// A super administrator belongs to no hospital. That is a scope, not a broken
/// account: the platform view answers with every hospital rolled up, and the
/// hospital views stay exactly as scoped as they were.
/// </summary>
public class AnalyticsTests(MedCoreApiFactory factory) : IClassFixture<MedCoreApiFactory>
{
    [Fact]
    public async Task The_super_admin_gets_a_platform_view_instead_of_an_error()
    {
        var superAdmin = await ApiClient.LoginAsync(factory, "superadmin@medcore.local");

        var overview = await superAdmin.GetAsync<AnalyticsOverviewResponse>("/api/analytics/overview");

        Assert.Equal(HttpStatusCode.OK, overview.Status);
        var data = overview.Body!.Data!;
        Assert.Equal("platform", data.Scope.Kind);
        Assert.Null(data.Scope.HospitalId);
        Assert.True(data.Hospitals.Count >= 2, $"Expected every seeded hospital in the platform view, got {data.Hospitals.Count}.");

        // The headline figures are the sum of the hospitals on the platform.
        Assert.Equal(data.Hospitals.Sum(h => h.Summary.AppointmentsToday), data.Summary.AppointmentsToday);
        Assert.Equal(data.Hospitals.Sum(h => h.Summary.TotalBeds), data.Summary.TotalBeds);
        Assert.Equal(data.Hospitals.Sum(h => h.Summary.RevenueToday), data.Summary.RevenueToday);
        Assert.True(data.Summary.TotalBeds > 0, "The platform view should carry the seeded beds.");
    }

    [Fact]
    public async Task The_super_admin_summary_endpoint_answers_with_platform_totals()
    {
        var superAdmin = await ApiClient.LoginAsync(factory, "superadmin@medcore.local");
        var overview = await superAdmin.GetAsync<AnalyticsOverviewResponse>("/api/analytics/overview");
        var summary = await superAdmin.GetAsync<DashboardSummaryResponse>("/api/analytics/summary");

        Assert.Equal(HttpStatusCode.OK, summary.Status);
        Assert.Equal(overview.Body!.Data!.Summary.TotalBeds, summary.Body!.Data!.TotalBeds);
        Assert.Equal(overview.Body.Data.Summary.AppointmentsToday, summary.Body.Data.AppointmentsToday);
    }

    [Fact]
    public async Task A_hospital_admin_sees_only_their_own_hospital()
    {
        var admin = await ApiClient.LoginAsync(factory, "admin@sunrise.medcore.local");

        var overview = await admin.GetAsync<AnalyticsOverviewResponse>("/api/analytics/overview");

        Assert.Equal(HttpStatusCode.OK, overview.Status);
        var data = overview.Body!.Data!;
        Assert.Equal("hospital", data.Scope.Kind);
        Assert.Equal(admin.HospitalId(), data.Scope.HospitalId);
        var only = Assert.Single(data.Hospitals);
        Assert.Equal(admin.HospitalId(), only.HospitalId);
        Assert.Equal(only.Summary.TotalBeds, data.Summary.TotalBeds);
        Assert.Equal(only.Summary.RevenueToday, data.Summary.RevenueToday);
    }

    [Fact]
    public async Task A_hospital_admin_cannot_ask_for_another_hospitals_analytics()
    {
        var admin = await ApiClient.LoginAsync(factory, "admin@sunrise.medcore.local");
        var kaveri = await ApiClient.LoginAsync(factory, "admin@kaveri.medcore.local");

        var attempt = await admin.GetAsync<JsonElement>($"/api/analytics/overview?hospitalId={kaveri.HospitalId()}");

        Assert.Equal(HttpStatusCode.Forbidden, attempt.Status);
    }

    [Fact]
    public async Task A_super_admin_can_still_narrow_the_view_to_one_hospital()
    {
        var superAdmin = await ApiClient.LoginAsync(factory, "superadmin@medcore.local");
        var kaveri = await ApiClient.LoginAsync(factory, "admin@kaveri.medcore.local");

        var overview = await superAdmin.GetAsync<AnalyticsOverviewResponse>($"/api/analytics/overview?hospitalId={kaveri.HospitalId()}");

        Assert.Equal(HttpStatusCode.OK, overview.Status);
        var data = overview.Body!.Data!;
        Assert.Equal("hospital", data.Scope.Kind);
        Assert.Equal(kaveri.HospitalId(), data.Scope.HospitalId);
        Assert.Single(data.Hospitals);
    }
}

public record AnalyticsScopeResponse(string Kind, Guid? HospitalId, string? HospitalName);

public record DashboardSummaryResponse(
    decimal RevenueToday,
    int AppointmentsToday,
    int PatientsToday,
    int OccupiedBeds,
    int TotalBeds,
    int ActiveDoctors,
    int LowStockMedicines,
    int PendingLabApprovals);

public record HospitalSummaryResponse(Guid HospitalId, string HospitalName, string Status, DashboardSummaryResponse Summary);

public record SeriesResponse(string Label, decimal Value);

public record DepartmentLoadResponse(string Department, int Appointments, int Doctors);

public record AnalyticsOverviewResponse(
    DashboardSummaryResponse Summary,
    List<SeriesResponse> RevenueLast7Days,
    List<SeriesResponse> AppointmentVolumeLast7Days,
    List<DepartmentLoadResponse> DepartmentLoad,
    List<SeriesResponse> PatientGrowthLast30Days,
    AnalyticsScopeResponse Scope,
    List<HospitalSummaryResponse> Hospitals);
