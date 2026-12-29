using System.Net;
using System.Text.Json;
using Xunit;

namespace MedCore.IntegrationTests;

public class RbacTests(MedCoreApiFactory factory) : IClassFixture<MedCoreApiFactory>
{
    [Fact]
    public async Task Anonymous_callers_are_refused_on_protected_endpoints()
    {
        var http = factory.CreateClient();
        var response = await http.GetAsync("/api/patients/00000000-0000-0000-0000-000000000001");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A_receptionist_cannot_write_a_medical_record()
    {
        var reception = await ApiClient.LoginAsync(factory, "reception.sunrise@medcore.local");
        var doctor = await reception.FirstDoctorAsync();
        var patient = await reception.FirstPatientAsync();
        var appointment = await reception.BookAsync(patient.Id, doctor.Id, TestData.FreeSlot(36, 9));

        var (status, _) = await reception.PostAsync<object>("/api/medical-records", new
        {
            appointmentId = appointment.Id,
            chiefComplaint = "Fever"
        });

        Assert.Equal(HttpStatusCode.Forbidden, status);
    }

    [Fact]
    public async Task A_patient_cannot_read_the_analytics_of_their_hospital()
    {
        var reception = await ApiClient.LoginAsync(factory, "reception.sunrise@medcore.local");
        var created = await reception.PostAsync<JsonElement>($"/api/hospitals/{reception.HospitalId()}/patients", new
        {
            firstName = "Curious",
            lastName = "Patient",
            dateOfBirth = "1998-03-03",
            gender = "Female",
            email = $"curious.{Guid.NewGuid():N}@example.com",
            createPortalAccount = true,
            initialPassword = "Curious@2026!"
        });

        var portal = await ApiClient.LoginAsync(factory, created.Body!.Data.GetProperty("email").GetString()!, "Curious@2026!");
        var (status, _) = await portal.GetAsync<JsonElement>("/api/analytics/summary");
        Assert.Equal(HttpStatusCode.Forbidden, status);
    }

    [Fact]
    public async Task A_lab_technician_cannot_order_a_lab_test()
    {
        var lab = await ApiClient.LoginAsync(factory, "lab.sunrise@medcore.local");
        var patient = await lab.FirstPatientAsync();

        var (status, _) = await lab.PostAsync<object>("/api/lab/orders", new
        {
            patientId = patient.Id,
            priority = "Routine",
            testCodes = new[] { "HGB" }
        });

        Assert.Equal(HttpStatusCode.Forbidden, status);
    }

    [Fact]
    public async Task Only_a_super_admin_can_onboard_a_hospital()
    {
        var admin = await ApiClient.LoginAsync(factory, "admin@sunrise.medcore.local");
        var (status, _) = await admin.PostAsync<object>("/api/hospitals", new
        {
            name = "Rogue Hospital",
            slug = $"rogue-{Guid.NewGuid():N}",
            email = "rogue@example.com",
            phone = "+919000000000",
            adminEmail = $"rogue.admin.{Guid.NewGuid():N}@example.com",
            adminFirstName = "Rogue",
            adminLastName = "Admin",
            adminPassword = "Rogue@2026!!"
        });

        Assert.Equal(HttpStatusCode.Forbidden, status);
    }
}
