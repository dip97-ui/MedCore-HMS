using System.ComponentModel.DataAnnotations;
using MedCore.Domain;

namespace MedCore.Application.Dtos;

public record CreateInvoiceItemRequest(
    InvoiceItemCategory Category,
    [property: Required, MaxLength(160)] string Description,
    [property: Range(1, 1000)] int Quantity,
    [property: Range(0, 10000000)] decimal UnitPrice,
    string? RefId);

public record CreateInvoiceRequest(
    Guid PatientId,
    Guid? AppointmentId,
    IReadOnlyList<CreateInvoiceItemRequest> Items,
    decimal Discount = 0,
    decimal Tax = 0);

public record AddInvoiceItemsRequest([property: Required, MinLength(1)] IReadOnlyList<CreateInvoiceItemRequest> Items);

public record RecordPaymentRequest(PaymentProvider Provider, [property: Range(0.01, 10000000)] decimal Amount, string? Reference);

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

public record AnalyticsOverviewDto(
    DashboardSummaryDto Summary,
    IReadOnlyList<SeriesPointDto> RevenueLast7Days,
    IReadOnlyList<SeriesPointDto> AppointmentVolumeLast7Days,
    IReadOnlyList<DepartmentLoadDto> DepartmentLoad,
    IReadOnlyList<SeriesPointDto> PatientGrowthLast30Days);

public record AuditLogDto(Guid Id, string Action, string EntityType, string? EntityId, string? UserEmail, string? Ip, DateTimeOffset CreatedAt);
