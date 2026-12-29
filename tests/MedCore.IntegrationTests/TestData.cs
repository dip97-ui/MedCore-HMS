using System.Net;
using System.Net.Http.Json;

namespace MedCore.IntegrationTests;

public static class TestData
{
    public static Guid HospitalId(this ApiClient api) => api.User!.HospitalId!.Value;

    public static async Task<DoctorResponse> FirstDoctorAsync(this ApiClient api)
    {
        var (status, body) = await api.GetAsync<List<DoctorResponse>>($"/api/hospitals/{api.HospitalId()}/doctors?pageSize=5");
        if (status != HttpStatusCode.OK || body?.Data is null || body.Data.Count == 0)
            throw new InvalidOperationException($"No doctors available for hospital {api.HospitalId()} ({status}).");
        return body.Data[0];
    }

    public static async Task<PatientResponse> FirstPatientAsync(this ApiClient api)
    {
        var (status, body) = await api.GetAsync<List<PatientResponse>>($"/api/hospitals/{api.HospitalId()}/patients?pageSize=5");
        if (status != HttpStatusCode.OK || body?.Data is null || body.Data.Count == 0)
            throw new InvalidOperationException($"No patients available for hospital {api.HospitalId()} ({status}).");
        return body.Data[0];
    }

    /// <summary>
    /// A bookable slot well past the seeded history. The same arguments always
    /// produce the same instant (so a test can aim two bookings at one slot), and
    /// different arguments never collide.
    /// </summary>
    public static DateTimeOffset FreeSlot(int dayOffset = 45, int hour = 11)
    {
        var date = DateTimeOffset.UtcNow.Date.AddDays(60);
        while (date.DayOfWeek != DayOfWeek.Monday) date = date.AddDays(1);
        // Two hour spacing keeps different calls from overlapping the same patient.
        return new DateTimeOffset(date.AddMinutes((dayOffset * 120) + (hour * 30)), TimeSpan.Zero);
    }

    public static async Task<AppointmentResponse> BookAsync(
        this ApiClient api, Guid patientId, Guid doctorId, DateTimeOffset start, string? reason = "Routine")
    {
        var (status, body) = await api.PostAsync<AppointmentResponse>("/api/appointments", new
        {
            patientId,
            doctorId,
            start,
            type = "Opd",
            reason
        });

        if (status != HttpStatusCode.Created || body?.Data is null)
        {
            var raw = await api.Http.PostAsJsonAsync("/api/appointments", new { patientId, doctorId, start, type = "Opd", reason });
            throw new InvalidOperationException($"Booking failed with {status}: {await raw.Content.ReadAsStringAsync()}");
        }
        return body.Data;
    }
}
