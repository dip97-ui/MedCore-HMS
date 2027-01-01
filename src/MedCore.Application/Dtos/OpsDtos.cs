using System.ComponentModel.DataAnnotations;
using MedCore.Domain;

namespace MedCore.Application.Dtos;

public record CreateInvoiceItemRequest(
    InvoiceItemCategory Category,
    [Required, MaxLength(160)] string Description,
    [Range(1, 1000)] int Quantity,
    [Range(0, 10000000)] decimal UnitPrice,
    string? RefId);

public record CreateInvoiceRequest(
    Guid PatientId,
    Guid? AppointmentId,
    IReadOnlyList<CreateInvoiceItemRequest> Items,
    decimal Discount = 0,
    decimal Tax = 0);

public record AddInvoiceItemsRequest([Required, MinLength(1)] IReadOnlyList<CreateInvoiceItemRequest> Items);

public record RecordPaymentRequest(PaymentProvider Provider, [Range(0.01, 10000000)] decimal Amount, string? Reference);

public record InvoiceItemDto(Guid Id, InvoiceItemCategory Category, string Description, int Quantity, decimal UnitPrice, decimal LineTotal);

public record PaymentDto(Guid Id, PaymentProvider Provider, decimal Amount, PaymentStatus Status, DateTimeOffset? PaidAt, string? Reference);

public record InvoiceDto(
    Guid Id, string InvoiceNo, Guid PatientId, string PatientName, InvoiceStatus Status,
    decimal Subtotal, decimal Discount, decimal Tax, decimal Total, decimal AmountPaid, decimal Balance,
    DateTimeOffset? IssuedAt, DateTimeOffset? DueAt,
    IReadOnlyList<InvoiceItemDto> Items, IReadOnlyList<PaymentDto> Payments);

public record NotificationDto(
    Guid Id, NotificationType Type, NotificationChannel Channel, string Title, string Body,
    string? EntityType, string? EntityId, DateTimeOffset CreatedAt, DateTimeOffset? ReadAt);

public record DashboardSummaryDto(
    decimal RevenueToday,
    int AppointmentsToday,
    int PatientsToday,
    int OccupiedBeds,
    int TotalBeds,
    int ActiveDoctors,
    int LowStockMedicines,
    int PendingLabApprovals);

public record SeriesPointDto(string Label, decimal Value);

public record DepartmentLoadDto(string Department, int Appointments, int Doctors);

/// <summary>
/// What the numbers cover: one hospital, or every hospital on the platform.
/// A super administrator belongs to no hospital, so "platform" is the scope
/// that describes their view rather than an error.
/// </summary>
public record AnalyticsScopeDto(string Kind, Guid? HospitalId, string? HospitalName)
{
    public const string HospitalKind = "hospital";
    public const string PlatformKind = "platform";
}

/// <summary>One row of the platform view: a hospital and its own figures.</summary>
public record HospitalSummaryDto(
    Guid HospitalId,
    string HospitalName,
    HospitalStatus Status,
    DashboardSummaryDto Summary);

public record AnalyticsOverviewDto(
    DashboardSummaryDto Summary,
    IReadOnlyList<SeriesPointDto> RevenueLast7Days,
    IReadOnlyList<SeriesPointDto> AppointmentVolumeLast7Days,
    IReadOnlyList<DepartmentLoadDto> DepartmentLoad,
    IReadOnlyList<SeriesPointDto> PatientGrowthLast30Days,
    AnalyticsScopeDto Scope,
    IReadOnlyList<HospitalSummaryDto> Hospitals);

public record AuditLogDto(Guid Id, string Action, string EntityType, string? EntityId, string? UserEmail, string? Ip, DateTimeOffset CreatedAt);
