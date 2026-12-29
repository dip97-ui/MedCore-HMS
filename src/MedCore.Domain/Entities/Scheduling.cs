using MedCore.Domain.Exceptions;

namespace MedCore.Domain.Entities;

/// <summary>
/// A booked visit. The state machine lives here so that every entry point
/// (controller, background worker, seed script) obeys the same transitions.
/// </summary>
public class Appointment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid HospitalId { get; set; }
    public Hospital Hospital { get; set; } = null!;
    public Guid PatientId { get; set; }
    public Patient Patient { get; set; } = null!;
    public Guid DoctorId { get; set; }
    public Doctor Doctor { get; set; } = null!;
    public Guid? DepartmentId { get; set; }
    public Department? Department { get; set; }
    public DateTimeOffset ScheduledStart { get; set; }
    public DateTimeOffset ScheduledEnd { get; set; }
    public AppointmentStatus Status { get; set; } = AppointmentStatus.Pending;
    public AppointmentType Type { get; set; } = AppointmentType.Opd;
    public string? Reason { get; set; }
    /// <summary>
    /// Set while the slot is held, cleared on cancellation. A filtered unique
    /// index on this column is what actually prevents two patients from taking
    /// the same doctor slot, even under concurrent requests.
    /// </summary>
    public string? SlotKey { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; } = null!;
    public DateTimeOffset? ConfirmedAt { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
    public string? CancellationReason { get; set; }
    public int Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? DeletedAt { get; set; }

    public static string BuildSlotKey(Guid doctorId, DateTimeOffset start) =>
        $"{doctorId:N}:{start.UtcDateTime:yyyyMMddTHHmmssZ}";

    public static Appointment Book(
        Guid hospitalId,
        Guid patientId,
        Guid doctorId,
        Guid? departmentId,
        DateTimeOffset start,
        DateTimeOffset end,
        AppointmentType type,
        Guid createdById,
        string? reason)
    {
        if (end <= start)
            throw DomainException.Validation("INVALID_SLOT", "The appointment must end after it starts.");
        if (start < DateTimeOffset.UtcNow.AddMinutes(-5))
            throw DomainException.Validation("SLOT_IN_PAST", "The appointment slot is in the past.");

        return new Appointment
        {
            HospitalId = hospitalId,
            PatientId = patientId,
            DoctorId = doctorId,
            DepartmentId = departmentId,
            ScheduledStart = start.ToUniversalTime(),
            ScheduledEnd = end.ToUniversalTime(),
            Type = type,
            CreatedById = createdById,
            Reason = reason,
            // Emergency visits bypass slot availability, so they do not hold the slot key.
            SlotKey = type == AppointmentType.Emergency ? null : BuildSlotKey(doctorId, start),
            Status = type == AppointmentType.Emergency ? AppointmentStatus.Confirmed : AppointmentStatus.Pending,
            ConfirmedAt = type == AppointmentType.Emergency ? DateTimeOffset.UtcNow : null
        };
    }

    public void Confirm()
    {
        if (Status != AppointmentStatus.Pending)
            throw DomainException.Conflict("INVALID_TRANSITION", $"Cannot confirm an appointment that is {Status}.");
        Status = AppointmentStatus.Confirmed;
        ConfirmedAt = DateTimeOffset.UtcNow;
    }

    public void Start()
    {
        if (Status is not (AppointmentStatus.Confirmed or AppointmentStatus.Pending))
            throw DomainException.Conflict("INVALID_TRANSITION", $"Cannot start an appointment that is {Status}.");
        Status = AppointmentStatus.InProgress;
        StartedAt = DateTimeOffset.UtcNow;
        ConfirmedAt ??= StartedAt;
    }

    public void Complete()
    {
        if (Status != AppointmentStatus.InProgress)
            throw DomainException.Conflict("INVALID_TRANSITION", $"Cannot complete an appointment that is {Status}.");
        Status = AppointmentStatus.Completed;
        CompletedAt = DateTimeOffset.UtcNow;
    }

    public void MarkNoShow()
    {
        if (Status is not (AppointmentStatus.Pending or AppointmentStatus.Confirmed))
            throw DomainException.Conflict("INVALID_TRANSITION", $"Cannot mark a {Status} appointment as no-show.");
        Status = AppointmentStatus.NoShow;
        // The slot stays held: a no-show still consumed the doctor's time.
    }

    public void Cancel(string? reason)
    {
        if (Status is AppointmentStatus.Completed or AppointmentStatus.Cancelled)
            throw DomainException.Conflict("INVALID_TRANSITION", $"Cannot cancel an appointment that is {Status}.");
        Status = AppointmentStatus.Cancelled;
        CancelledAt = DateTimeOffset.UtcNow;
        CancellationReason = reason;
        // Free the slot for someone else.
        SlotKey = null;
    }

    public bool IsActiveHold => Status is AppointmentStatus.Pending or AppointmentStatus.Confirmed or AppointmentStatus.InProgress;
}
