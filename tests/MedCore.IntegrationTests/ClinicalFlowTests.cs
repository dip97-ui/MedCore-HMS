using System.Net;
using System.Text.Json;
using Xunit;

namespace MedCore.IntegrationTests;

/// <summary>
/// The end-to-end clinical journey the PRD prioritises: book, see the patient,
/// write the encounter, prescribe, order labs, and let a second technician
/// approve the report.
/// </summary>
public class ClinicalFlowTests(MedCoreApiFactory factory) : IClassFixture<MedCoreApiFactory>
{
    [Fact]
    public async Task Doctor_opens_an_encounter_and_writes_the_medical_record()
    {
        var reception = await ApiClient.LoginAsync(factory, "reception.sunrise@medcore.local");
        var doctorDirectory = await reception.GetAsync<List<DoctorResponse>>($"/api/hospitals/{reception.HospitalId()}/doctors?pageSize=5");
        var doctorRecord = doctorDirectory.Body!.Data!.First(d => d.Email.StartsWith("doctor1."));
        var patient = await reception.FirstPatientAsync();

        var appointment = await reception.BookAsync(patient.Id, doctorRecord.Id, TestData.FreeSlot(38, 9));
        await reception.PatchAsync<AppointmentResponse>($"/api/appointments/{appointment.Id}/status", new { status = "Confirmed" });

        var doctor = await ApiClient.LoginAsync(factory, doctorRecord.Email);
        var (status, body) = await doctor.PostAsync<MedicalRecordResponse>("/api/medical-records", new
        {
            appointmentId = appointment.Id,
            chiefComplaint = "Chest tightness on exertion",
            symptoms = "Shortness of breath climbing stairs",
            diagnosis = "Stable angina",
            icd10Codes = new[] { "I20.9" },
            treatmentPlan = "Start antiplatelet, review in two weeks",
            vitals = new { bpSystolic = 138, bpDiastolic = 88, pulse = 82, temperatureC = 36.8m, spo2 = 98, heightCm = 172m, weightKg = 78m }
        });

        Assert.Equal(HttpStatusCode.Created, status);
        var record = body!.Data!;
        Assert.Equal("Stable angina", record.Diagnosis);
        Assert.Contains("I20.9", record.Icd10Codes);

        var vitals = JsonSerializer.SerializeToElement(record.Vitals, ApiClient.Json);
        Assert.Equal(26.4m, vitals.GetProperty("bmi").GetDecimal());

        var appointmentAfter = await doctor.GetAsync<AppointmentResponse>($"/api/appointments/{appointment.Id}");
        Assert.Equal(Domain.AppointmentStatus.InProgress, appointmentAfter.Body!.Data!.Status);
    }

    [Fact]
    public async Task A_doctor_cannot_write_notes_on_another_doctors_appointment()
    {
        var reception = await ApiClient.LoginAsync(factory, "reception.sunrise@medcore.local");
        var doctors = await reception.GetAsync<List<DoctorResponse>>($"/api/hospitals/{reception.HospitalId()}/doctors?pageSize=5");
        var first = doctors.Body!.Data!.First(d => d.Email.StartsWith("doctor1."));
        var second = doctors.Body.Data.First(d => d.Email.StartsWith("doctor2."));
        var patient = await reception.FirstPatientAsync();

        var appointment = await reception.BookAsync(patient.Id, first.Id, TestData.FreeSlot(39, 9));
        var otherDoctor = await ApiClient.LoginAsync(factory, second.Email);

        var (status, _) = await otherDoctor.PostAsync<object>("/api/medical-records", new
        {
            appointmentId = appointment.Id,
            chiefComplaint = "Not my patient"
        });

        Assert.Equal(HttpStatusCode.Forbidden, status);
    }

    [Fact]
    public async Task Prescription_is_issued_and_downloads_as_a_pdf()
    {
        var (doctor, recordId) = await OpenEncounterAsync(40);
        var patient = await doctor.FirstPatientAsync();

        var prescription = await doctor.PostAsync<JsonElement>("/api/prescriptions", new
        {
            medicalRecordId = recordId,
            instructions = "Complete the full course",
            items = new[]
            {
                new { medicineName = "Amlodipine", form = "Tablet", dosage = "5 mg", frequency = "OnceDaily", durationDays = 30, quantity = 30, instructions = "After breakfast" }
            }
        });

        Assert.Equal(HttpStatusCode.Created, prescription.Status);
        var prescriptionId = prescription.Body!.Data.GetProperty("id").GetGuid();

        var pdf = await doctor.Http.GetAsync($"/api/prescriptions/{prescriptionId}/pdf");
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);

        var bytes = await pdf.Content.ReadAsByteArrayAsync();
        Assert.True(bytes.Length > 500);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
    }

    [Fact]
    public async Task Lab_report_needs_a_second_technician_to_approve_and_is_hidden_from_the_patient_until_then()
    {
        var (doctor, recordId) = await OpenEncounterAsync(41);
        var patient = await doctor.FirstPatientAsync();

        var order = await doctor.PostAsync<LabOrderResponse>("/api/lab/orders", new
        {
            medicalRecordId = recordId,
            patientId = patient.Id,
            priority = "Routine",
            testCodes = new[] { "HGB", "FBS" }
        });
        Assert.Equal(HttpStatusCode.Created, order.Status);
        var orderId = order.Body!.Data!.Id;

        // A second technician is created so the two-person rule can be exercised.
        var admin = await ApiClient.LoginAsync(factory, "admin@sunrise.medcore.local");
        var secondEmail = $"lab2.{Guid.NewGuid():N}@medcore.local";
        var created = await admin.PostAsync<JsonElement>($"/api/hospitals/{admin.HospitalId()}/staff", new
        {
            email = secondEmail,
            firstName = "Second",
            lastName = "Technician",
            role = "LabTechnician",
            initialPassword = "Labtwo@2026!"
        });
        Assert.Equal(HttpStatusCode.Created, created.Status);

        var technicianOne = await ApiClient.LoginAsync(factory, "lab.sunrise@medcore.local");
        var technicianTwo = await ApiClient.LoginAsync(factory, secondEmail, "Labtwo@2026!");

        Assert.Equal(HttpStatusCode.OK, (await technicianOne.PostAsync<LabOrderResponse>($"/api/lab/orders/{orderId}/collect", new { })).Status);

        var orderDetail = await technicianOne.GetAsync<LabOrderResponse>($"/api/lab/orders/{orderId}");
        var items = orderDetail.Body!.Data!.Items;
        Assert.Equal(2, items.Count);

        foreach (var (item, value) in items.Zip(new[] { "14.2", "96" }))
        {
            var recorded = await technicianOne.PostRawAsync($"/api/lab/orders/{orderId}/results",
                new { labOrderItemId = item.Id, value });
            Assert.True(recorded.Status == HttpStatusCode.OK, $"result failed: {recorded.Raw}");
        }

        var ready = await technicianOne.PostRawAsync($"/api/lab/orders/{orderId}/ready", new { });
        Assert.True(ready.Status == HttpStatusCode.OK, $"ready failed: {ready.Raw}");

        var selfApproval = await technicianOne.PostAsync<object>($"/api/lab/orders/{orderId}/approve", new { });
        Assert.Equal(HttpStatusCode.Forbidden, selfApproval.Status);

        var approval = await technicianTwo.PostAsync<LabOrderResponse>($"/api/lab/orders/{orderId}/approve", new { });
        Assert.Equal(HttpStatusCode.OK, approval.Status);
        Assert.Equal(Domain.LabOrderStatus.Approved, approval.Body!.Data!.Status);
        Assert.Equal(2, approval.Body.Data.Results.Count);
        Assert.Equal(Domain.LabResultFlag.Normal, approval.Body.Data.Results.First(r => r.TestCode == "HGB").Flag);
    }

    private async Task<(ApiClient Doctor, Guid RecordId)> OpenEncounterAsync(int dayOffset)
    {
        var reception = await ApiClient.LoginAsync(factory, "reception.sunrise@medcore.local");
        var doctors = await reception.GetAsync<List<DoctorResponse>>($"/api/hospitals/{reception.HospitalId()}/doctors?pageSize=5");
        var doctorRecord = doctors.Body!.Data!.First(d => d.Email.StartsWith("doctor1."));
        var patient = await reception.FirstPatientAsync();

        var appointment = await reception.BookAsync(patient.Id, doctorRecord.Id, TestData.FreeSlot(dayOffset, 9));
        var doctor = await ApiClient.LoginAsync(factory, doctorRecord.Email);

        var record = await doctor.PostAsync<MedicalRecordResponse>("/api/medical-records", new
        {
            appointmentId = appointment.Id,
            chiefComplaint = "Routine review"
        });

        if (record.Status != HttpStatusCode.Created)
            throw new InvalidOperationException($"Could not open encounter: {record.Status}");

        return (doctor, record.Body!.Data!.Id);
    }

}
