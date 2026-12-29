namespace MedCore.Domain;

public enum Role
{
    SuperAdmin,
    HospitalAdmin,
    Doctor,
    Nurse,
    Receptionist,
    LabTechnician,
    Pharmacist,
    Accountant,
    Patient
}

public enum HospitalStatus
{
    Pending,
    Verified,
    Suspended
}

public enum Gender
{
    Male,
    Female,
    Other
}

public enum RoomType
{
    General,
    Private,
    IntensiveCare,
    OperationTheatre
}

public enum AppointmentType
{
    Opd,
    FollowUp,
    Emergency
}

public enum AppointmentStatus
{
    Pending,
    Confirmed,
    InProgress,
    Completed,
    Cancelled,
    NoShow
}

public enum PrescriptionStatus
{
    Issued,
    PartiallyDispensed,
    Dispensed,
    Cancelled
}

public enum MedicineForm
{
    Tablet,
    Capsule,
    Syrup,
    Injection,
    Topical,
    Drops,
    Inhaler
}

public enum DoseFrequency
{
    OnceDaily,
    TwiceDaily,
    ThriceDaily,
    FourTimesDaily,
    WhenRequired,
    AtBedtime
}

public enum LabOrderStatus
{
    Ordered,
    SampleCollected,
    Processing,
    ResultReady,
    Approved,
    Cancelled
}

public enum LabOrderPriority
{
    Routine,
    Urgent,
    Stat
}

public enum LabResultFlag
{
    Normal,
    Low,
    High,
    Critical
}

public enum InvoiceStatus
{
    Draft,
    Issued,
    PartiallyPaid,
    Paid,
    Cancelled
}

public enum InvoiceItemCategory
{
    Consultation,
    Laboratory,
    Pharmacy,
    Room,
    Procedure,
    Other
}

public enum PaymentProvider
{
    Stripe,
    Razorpay,
    Cash
}

public enum PaymentStatus
{
    Pending,
    Succeeded,
    Failed,
    Refunded
}

public enum NotificationChannel
{
    InApp,
    Email,
    Sms
}

public enum NotificationType
{
    AppointmentConfirmed,
    AppointmentReminder,
    AppointmentCancelled,
    LabReportReady,
    PrescriptionReady,
    InvoiceIssued,
    PaymentReceived,
    LowStock,
    ExpiryAlert,
    EmergencyAppointment,
    AccountVerification,
    PasswordReset
}

public enum OtpPurpose
{
    EmailVerification,
    PhoneVerification,
    PasswordReset
}

public enum AttachmentKind
{
    Scan,
    Image,
    LabReport,
    PrescriptionPdf
}
