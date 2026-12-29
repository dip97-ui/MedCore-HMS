using System.Net;
using Xunit;

namespace MedCore.IntegrationTests;

public class BookingTests(MedCoreApiFactory factory) : IClassFixture<MedCoreApiFactory>
{
    [Fact]
    public async Task Two_bookings_for_the_same_slot_produce_one_appointment()
    {
        var reception = await ApiClient.LoginAsync(factory, "reception.sunrise@medcore.local");
        var doctor = await reception.FirstDoctorAsync();
        var patientA = await reception.FirstPatientAsync();

        var patients = await reception.GetAsync<List<PatientResponse>>($"/api/hospitals/{reception.HospitalId()}/patients?pageSize=10");
        var patientB = patients.Body!.Data![1];

        var slot = TestData.FreeSlot(31, 9);
        await reception.BookAsync(patientA.Id, doctor.Id, slot);

        var (secondStatus, secondBody) = await reception.PostAsync<object>("/api/appointments", new
        {
            patientId = patientB.Id,
            doctorId = doctor.Id,
            start = slot,
            type = "Opd"
        });

        Assert.Equal(HttpStatusCode.Conflict, secondStatus);
    }

    [Fact]
    public async Task A_patient_cannot_hold_two_appointments_at_the_same_time()
    {
        var reception = await ApiClient.LoginAsync(factory, "reception.sunrise@medcore.local");
        var doctors = await reception.GetAsync<List<DoctorResponse>>($"/api/hospitals/{reception.HospitalId()}/doctors?pageSize=5");
        var patient = await reception.FirstPatientAsync();

        var slot = TestData.FreeSlot(32, 10);
        await reception.BookAsync(patient.Id, doctors.Body!.Data![0].Id, slot);

        var (status, _) = await reception.PostAsync<object>("/api/appointments", new
        {
            patientId = patient.Id,
            doctorId = doctors.Body.Data[1].Id,
            start = slot,
            type = "Opd"
        });

        Assert.Equal(HttpStatusCode.Conflict, status);
    }

    [Fact]
    public async Task Cancelling_frees_the_slot_for_the_next_patient()
    {
        var reception = await ApiClient.LoginAsync(factory, "reception.sunrise@medcore.local");
        var doctor = await reception.FirstDoctorAsync();
        var patients = await reception.GetAsync<List<PatientResponse>>($"/api/hospitals/{reception.HospitalId()}/patients?pageSize=10");
        var first = patients.Body!.Data![2];
        var second = patients.Body.Data[3];

        var slot = TestData.FreeSlot(33, 9);
        var appointment = await reception.BookAsync(first.Id, doctor.Id, slot);

        var cancelled = await reception.PatchAsync<AppointmentResponse>($"/api/appointments/{appointment.Id}/status", new { status = "Cancelled", reason = "Patient request" });
        Assert.Equal(HttpStatusCode.OK, cancelled.Status);

        var rebooked = await reception.BookAsync(second.Id, doctor.Id, slot);
        Assert.Equal(slot, rebooked.Start);
    }

    [Fact]
    public async Task The_appointment_lifecycle_moves_through_confirmed_in_progress_completed()
    {
        var reception = await ApiClient.LoginAsync(factory, "reception.sunrise@medcore.local");
        var doctor = await reception.FirstDoctorAsync();
        var patient = await reception.FirstPatientAsync();
        var appointment = await reception.BookAsync(patient.Id, doctor.Id, TestData.FreeSlot(34, 9));

        Assert.Equal(Domain.AppointmentStatus.Pending, appointment.Status);

        var confirmed = await reception.PatchAsync<AppointmentResponse>($"/api/appointments/{appointment.Id}/status", new { status = "Confirmed" });
        Assert.Equal(Domain.AppointmentStatus.Confirmed, confirmed.Body!.Data!.Status);

        var started = await reception.PatchAsync<AppointmentResponse>($"/api/appointments/{appointment.Id}/status", new { status = "InProgress" });
        Assert.Equal(Domain.AppointmentStatus.InProgress, started.Body!.Data!.Status);

        var completed = await reception.PatchAsync<AppointmentResponse>($"/api/appointments/{appointment.Id}/status", new { status = "Completed" });
        Assert.Equal(Domain.AppointmentStatus.Completed, completed.Body!.Data!.Status);

        var backwards = await reception.PatchAsync<object>($"/api/appointments/{appointment.Id}/status", new { status = "Confirmed" });
        Assert.Equal(HttpStatusCode.Conflict, backwards.Status);
    }

    [Fact]
    public async Task Emergency_bookings_bypass_slot_availability()
    {
        var reception = await ApiClient.LoginAsync(factory, "reception.sunrise@medcore.local");
        var doctor = await reception.FirstDoctorAsync();
        var patients = await reception.GetAsync<List<PatientResponse>>($"/api/hospitals/{reception.HospitalId()}/patients?pageSize=10");
        var slot = TestData.FreeSlot(35, 9);

        await reception.BookAsync(patients.Body!.Data![4].Id, doctor.Id, slot);
        var (status, body) = await reception.PostAsync<AppointmentResponse>("/api/appointments", new
        {
            patientId = patients.Body.Data[5].Id,
            doctorId = doctor.Id,
            start = slot,
            type = "Emergency",
            reason = "Collapse in the lobby"
        });

        Assert.Equal(HttpStatusCode.Created, status);
        Assert.Equal(Domain.AppointmentStatus.Confirmed, body!.Data!.Status);
    }
}
