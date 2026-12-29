using System.Net;
using System.Text.Json;
using Xunit;

namespace MedCore.IntegrationTests;

/// <summary>
/// The tests the PRD calls critical: a tenant must never see another tenant's
/// clinical data, not even when it guesses a record id.
/// </summary>
public class TenancyTests(MedCoreApiFactory factory) : IClassFixture<MedCoreApiFactory>
{
    [Fact]
    public async Task A_hospital_admin_cannot_open_another_hospitals_patient()
    {
        var sunrise = await ApiClient.LoginAsync(factory, "admin@sunrise.medcore.local");
        var kaveri = await ApiClient.LoginAsync(factory, "admin@kaveri.medcore.local");

        var kaveriPatient = await kaveri.FirstPatientAsync();
        var attempt = await sunrise.GetAsync<JsonElement>($"/api/patients/{kaveriPatient.Id}");

        // The tenant query filter hides the row, so the caller gets "not found";
        // the service ownership check answers "forbidden" when the row is visible.
        // Either way the record is not disclosed.
        Assert.True(attempt.Status is HttpStatusCode.Forbidden or HttpStatusCode.NotFound,
            $"Expected the other tenant's patient to be hidden, got {(int)attempt.Status}.");
    }

    [Fact]
    public async Task A_hospital_admin_cannot_read_another_hospitals_record()
    {
        var sunrise = await ApiClient.LoginAsync(factory, "admin@sunrise.medcore.local");
        var kaveri = await ApiClient.LoginAsync(factory, "admin@kaveri.medcore.local");

        var kaveriHospitalId = kaveri.HospitalId();
        var attempt = await sunrise.GetAsync<JsonElement>($"/api/hospitals/{kaveriHospitalId}");

        Assert.Equal(HttpStatusCode.Forbidden, attempt.Status);
    }

    [Fact]
    public async Task Patient_lists_only_contain_the_callers_hospital()
    {
        var sunrise = await ApiClient.LoginAsync(factory, "admin@sunrise.medcore.local");
        var kaveri = await ApiClient.LoginAsync(factory, "admin@kaveri.medcore.local");

        var sunrisePatients = await sunrise.GetAsync<List<PatientResponse>>($"/api/hospitals/{sunrise.HospitalId()}/patients?pageSize=100");
        var kaveriPatients = await kaveri.GetAsync<List<PatientResponse>>($"/api/hospitals/{kaveri.HospitalId()}/patients?pageSize=100");

        Assert.Equal(HttpStatusCode.OK, sunrisePatients.Status);
        var sunriseIds = sunrisePatients.Body!.Data!.Select(p => p.Id).ToHashSet();
        var kaveriIds = kaveriPatients.Body!.Data!.Select(p => p.Id).ToHashSet();

        Assert.NotEmpty(sunriseIds);
        Assert.NotEmpty(kaveriIds);
        Assert.Empty(sunriseIds.Intersect(kaveriIds));
    }

    [Fact]
    public async Task A_patient_can_only_open_their_own_record()
    {
        var admin = await ApiClient.LoginAsync(factory, "admin@sunrise.medcore.local");
        var patients = await admin.GetAsync<List<PatientResponse>>($"/api/hospitals/{admin.HospitalId()}/patients?pageSize=10");
        var target = patients.Body!.Data![0];

        var reception = await ApiClient.LoginAsync(factory, "reception.sunrise@medcore.local");
        var created = await reception.PostAsync<JsonElement>($"/api/hospitals/{admin.HospitalId()}/patients", new
        {
            firstName = "Portal",
            lastName = "Owner",
            dateOfBirth = "1994-05-12",
            gender = "Female",
            email = $"portal.owner.{Guid.NewGuid():N}@example.com",
            createPortalAccount = true,
            initialPassword = "Portal@2026!"
        });

        Assert.Equal(HttpStatusCode.Created, created.Status);

        var portal = await ApiClient.LoginAsync(factory, created.Body!.Data.GetProperty("email").GetString()!, "Portal@2026!");
        var own = await portal.GetAsync<JsonElement>($"/api/patients/{created.Body.Data.GetProperty("id").GetGuid()}");
        var someoneElse = await portal.GetAsync<JsonElement>($"/api/patients/{target.Id}");

        Assert.Equal(HttpStatusCode.OK, own.Status);
        Assert.Equal(HttpStatusCode.Forbidden, someoneElse.Status);
    }

    [Fact]
    public async Task A_patient_booking_for_someone_else_is_refused()
    {
        var admin = await ApiClient.LoginAsync(factory, "admin@sunrise.medcore.local");
        var patients = await admin.GetAsync<List<PatientResponse>>($"/api/hospitals/{admin.HospitalId()}/patients?pageSize=10");
        var stranger = patients.Body!.Data![0];

        var reception = await ApiClient.LoginAsync(factory, "reception.sunrise@medcore.local");
        var created = await reception.PostAsync<JsonElement>($"/api/hospitals/{admin.HospitalId()}/patients", new
        {
            firstName = "Self",
            lastName = "Booker",
            dateOfBirth = "1990-01-01",
            gender = "Male",
            email = $"self.booker.{Guid.NewGuid():N}@example.com",
            createPortalAccount = true,
            initialPassword = "Selfbook@2026!"
        });
        Assert.Equal(HttpStatusCode.Created, created.Status);

        var portal = await ApiClient.LoginAsync(factory, created.Body!.Data.GetProperty("email").GetString()!, "Selfbook@2026!");
        var doctor = await admin.FirstDoctorAsync();

        var (status, _) = await portal.PostAsync<JsonElement>("/api/appointments", new
        {
            patientId = stranger.Id,
            doctorId = doctor.Id,
            start = TestData.FreeSlot(60, 12),
            type = "Opd"
        });

        Assert.Equal(HttpStatusCode.Forbidden, status);
    }
}
