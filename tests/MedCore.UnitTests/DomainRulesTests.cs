using MedCore.Domain;
using MedCore.Domain.Entities;
using MedCore.Domain.Exceptions;
using MedCore.Domain.Rules;
using Xunit;

namespace MedCore.UnitTests;

public class BmiCalculatorTests
{
    [Theory]
    [InlineData(170, 70, 24.2)]
    [InlineData(180, 90, 27.8)]
    [InlineData(150, 45, 20.0)]
    public void Computes_bmi_from_height_and_weight(decimal heightCm, decimal weightKg, decimal expected)
    {
        Assert.Equal(expected, BmiCalculator.Compute(heightCm, weightKg));
    }

    [Fact]
    public void Returns_null_when_either_measurement_is_missing_or_impossible()
    {
        Assert.Null(BmiCalculator.Compute(null, 70));
        Assert.Null(BmiCalculator.Compute(170, null));
        Assert.Null(BmiCalculator.Compute(0, 70));
        Assert.Null(BmiCalculator.Compute(170, -5));
    }

    [Theory]
    [InlineData(17.0, "Underweight")]
    [InlineData(22.0, "Normal")]
    [InlineData(27.0, "Overweight")]
    [InlineData(31.0, "Obese")]
    public void Classifies_bmi_into_who_bands(decimal bmi, string expected) =>
        Assert.Equal(expected, BmiCalculator.Classify(bmi));
}

public class LabFlagEvaluatorTests
{
    [Theory]
    [InlineData("14.2", 13.0, 17.5, LabResultFlag.Normal)]
    [InlineData("11.1", 13.0, 17.5, LabResultFlag.Low)]
    [InlineData("18.9", 13.0, 17.5, LabResultFlag.High)]
    [InlineData("Reactive", 13.0, 17.5, LabResultFlag.Normal)]
    [InlineData("14.2", null, null, LabResultFlag.Normal)]
    public void Flags_values_against_the_reference_range(string value, double? low, double? high, LabResultFlag expected)
    {
        Assert.Equal(expected, LabFlagEvaluator.Evaluate(value, (decimal?)low, (decimal?)high));
    }
}

public class SlotGeneratorTests
{
    private static DoctorAvailability Window(int day, int start, int end, int slot = 30) => new()
    {
        DayOfWeek = day,
        StartMinute = start,
        EndMinute = end,
        SlotMinutes = slot
    };

    [Fact]
    public void Expands_a_morning_window_into_half_hour_slots()
    {
        var day = new DateOnly(2027, 1, 4); // Monday
        var slots = SlotGenerator.ForDay([Window(1, 9 * 60, 11 * 60)], day, TimeSpan.FromMinutes(330));

        Assert.Equal(4, slots.Count);
        Assert.Equal(new DateTimeOffset(2027, 1, 4, 9, 0, 0, TimeSpan.FromMinutes(330)), slots[0].Start);
        Assert.Equal(new DateTimeOffset(2027, 1, 4, 10, 30, 0, TimeSpan.FromMinutes(330)), slots[^1].Start);
        Assert.Equal(slots[0].Start.AddMinutes(30), slots[0].End);
    }

    [Fact]
    public void Ignores_windows_for_other_days_and_inactive_windows()
    {
        var monday = new DateOnly(2027, 1, 4);
        var availability = new[]
        {
            Window(2, 9 * 60, 12 * 60),
            new DoctorAvailability { DayOfWeek = 1, StartMinute = 540, EndMinute = 720, SlotMinutes = 30, IsActive = false }
        };

        Assert.Empty(SlotGenerator.ForDay(availability, monday, TimeSpan.Zero));
    }

    [Fact]
    public void Never_emits_a_slot_that_runs_past_the_window()
    {
        var monday = new DateOnly(2027, 1, 4);
        var slots = SlotGenerator.ForDay([Window(1, 9 * 60, 9 * 60 + 45, slot: 30)], monday, TimeSpan.Zero);
        Assert.Single(slots);
    }
}

public class AppointmentLifecycleTests
{
    private static Appointment NewAppointment(AppointmentType type = AppointmentType.Opd) =>
        Appointment.Book(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null,
            DateTimeOffset.UtcNow.AddHours(2), DateTimeOffset.UtcNow.AddHours(2).AddMinutes(30),
            type, Guid.NewGuid(), "checkup");

    [Fact]
    public void A_new_opd_appointment_starts_pending_and_holds_its_slot()
    {
        var appointment = NewAppointment();
        Assert.Equal(AppointmentStatus.Pending, appointment.Status);
        Assert.NotNull(appointment.SlotKey);
    }

    [Fact]
    public void An_emergency_appointment_is_confirmed_and_does_not_hold_a_slot()
    {
        var appointment = NewAppointment(AppointmentType.Emergency);
        Assert.Equal(AppointmentStatus.Confirmed, appointment.Status);
        Assert.Null(appointment.SlotKey);
    }

    [Fact]
    public void Follows_the_happy_path_pending_confirmed_in_progress_completed()
    {
        var appointment = NewAppointment();
        appointment.Confirm();
        appointment.Start();
        appointment.Complete();

        Assert.Equal(AppointmentStatus.Completed, appointment.Status);
        Assert.NotNull(appointment.ConfirmedAt);
        Assert.NotNull(appointment.StartedAt);
        Assert.NotNull(appointment.CompletedAt);
    }

    [Fact]
    public void Cancelling_releases_the_slot_for_someone_else()
    {
        var appointment = NewAppointment();
        appointment.Cancel("patient unwell");
        Assert.Equal(AppointmentStatus.Cancelled, appointment.Status);
        Assert.Null(appointment.SlotKey);
        Assert.Equal("patient unwell", appointment.CancellationReason);
    }

    [Fact]
    public void A_completed_appointment_cannot_be_cancelled()
    {
        var appointment = NewAppointment();
        appointment.Confirm();
        appointment.Start();
        appointment.Complete();

        Assert.Throws<DomainException>(() => appointment.Cancel("too late"));
    }

    [Fact]
    public void Cannot_complete_an_appointment_that_never_started()
    {
        var appointment = NewAppointment();
        Assert.Throws<DomainException>(() => appointment.Complete());
    }

    [Fact]
    public void A_no_show_keeps_the_slot_held()
    {
        var appointment = NewAppointment();
        var key = appointment.SlotKey;
        appointment.MarkNoShow();
        Assert.Equal(key, appointment.SlotKey);
    }

    [Fact]
    public void Rejects_a_slot_in_the_past_or_an_end_before_the_start()
    {
        Assert.Throws<DomainException>(() => Appointment.Book(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null,
            DateTimeOffset.UtcNow.AddHours(-3), DateTimeOffset.UtcNow.AddHours(-2),
            AppointmentType.Opd, Guid.NewGuid(), null));

        Assert.Throws<DomainException>(() => Appointment.Book(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null,
            DateTimeOffset.UtcNow.AddHours(2), DateTimeOffset.UtcNow.AddHours(1),
            AppointmentType.Opd, Guid.NewGuid(), null));
    }

    [Fact]
    public void Slot_keys_differ_per_doctor_and_per_start_time()
    {
        var doctor = Guid.NewGuid();
        var start = new DateTimeOffset(2027, 3, 1, 9, 0, 0, TimeSpan.Zero);
        Assert.NotEqual(Appointment.BuildSlotKey(doctor, start), Appointment.BuildSlotKey(doctor, start.AddMinutes(30)));
        Assert.NotEqual(Appointment.BuildSlotKey(doctor, start), Appointment.BuildSlotKey(Guid.NewGuid(), start));
    }
}

public class InvoiceTests
{
    private static Invoice NewInvoice()
    {
        var invoice = new Invoice { CreatedById = Guid.NewGuid() };
        return invoice;
    }

    [Fact]
    public void Totals_are_the_sum_of_line_items()
    {
        var invoice = NewInvoice();
        invoice.AddItem(InvoiceItemCategory.Consultation, "Consultation", 1, 600m);
        invoice.AddItem(InvoiceItemCategory.Laboratory, "Haemoglobin", 2, 250m);

        Assert.Equal(1100m, invoice.Subtotal);
        Assert.Equal(1100m, invoice.Total);
    }

    [Fact]
    public void Discount_and_tax_are_applied_to_the_total_only()
    {
        var invoice = NewInvoice();
        invoice.AddItem(InvoiceItemCategory.Consultation, "Consultation", 1, 1000m);
        invoice.ApplyDiscount(100m);
        invoice.ApplyTax(90m);

        Assert.Equal(1000m, invoice.Subtotal);
        Assert.Equal(990m, invoice.Total);
    }

    [Fact]
    public void An_invoice_cannot_be_issued_without_items()
    {
        Assert.Throws<DomainException>(() => NewInvoice().Issue(DateTimeOffset.UtcNow));
    }

    [Fact]
    public void Items_are_locked_once_the_invoice_is_issued()
    {
        var invoice = NewInvoice();
        invoice.AddItem(InvoiceItemCategory.Consultation, "Consultation", 1, 500m);
        invoice.Issue(DateTimeOffset.UtcNow);

        Assert.Throws<DomainException>(() => invoice.AddItem(InvoiceItemCategory.Other, "Extra", 1, 100m));
    }

    [Fact]
    public void Partial_then_full_payment_moves_the_status()
    {
        var invoice = NewInvoice();
        invoice.AddItem(InvoiceItemCategory.Consultation, "Consultation", 1, 1000m);
        invoice.Issue(DateTimeOffset.UtcNow);

        Assert.True(invoice.ApplyPayment(400m));
        Assert.Equal(InvoiceStatus.PartiallyPaid, invoice.Status);
        Assert.Equal(600m, invoice.Balance);

        Assert.True(invoice.ApplyPayment(600m));
        Assert.Equal(InvoiceStatus.Paid, invoice.Status);
        Assert.Equal(0m, invoice.Balance);
    }

    [Fact]
    public void A_payment_over_the_balance_is_refused()
    {
        var invoice = NewInvoice();
        invoice.AddItem(InvoiceItemCategory.Consultation, "Consultation", 1, 500m);
        invoice.Issue(DateTimeOffset.UtcNow);

        Assert.False(invoice.ApplyPayment(600m));
        Assert.Equal(0m, invoice.AmountPaid);
    }

    [Fact]
    public void A_draft_invoice_cannot_take_a_payment()
    {
        var invoice = NewInvoice();
        invoice.AddItem(InvoiceItemCategory.Consultation, "Consultation", 1, 500m);
        Assert.Throws<DomainException>(() => invoice.ApplyPayment(100m));
    }
}

public class PharmacyStockTests
{
    private static Medicine WithBatches(params (int quantity, int expiryDays)[] batches)
    {
        var medicine = new Medicine { Name = "Paracetamol", Strength = "500 mg", UnitPrice = 3m, ReorderLevel = 20 };
        var index = 0;
        foreach (var (quantity, expiryDays) in batches)
        {
            medicine.Batches.Add(new MedicineBatch
            {
                BatchNo = $"B{++index}",
                Quantity = quantity,
                ExpiryDate = new DateOnly(2027, 1, 1).AddDays(expiryDays)
            });
        }
        return medicine;
    }

    [Fact]
    public void Dispensing_consumes_the_oldest_batch_first()
    {
        var medicine = WithBatches((10, 30), (10, 5));
        var consumed = medicine.Dispense(12, new DateOnly(2027, 1, 1));

        Assert.Equal(2, consumed.Count);
        Assert.Equal("B2", consumed[0].Batch.BatchNo);
        Assert.Equal(10, consumed[0].Quantity);
        Assert.Equal("B1", consumed[1].Batch.BatchNo);
        Assert.Equal(2, consumed[1].Quantity);
        Assert.Equal(8, medicine.TotalQuantity);
    }

    [Fact]
    public void Expired_batches_are_never_dispensed()
    {
        var medicine = WithBatches((50, -1));
        var exception = Assert.Throws<DomainException>(() => medicine.Dispense(1, new DateOnly(2027, 1, 1)));
        Assert.Equal("INSUFFICIENT_STOCK", exception.Code);
    }

    [Fact]
    public void Quarantined_batches_are_never_dispensed()
    {
        var medicine = WithBatches((50, 30));
        medicine.Batches.First().Quarantine();
        Assert.Throws<DomainException>(() => medicine.Dispense(1, new DateOnly(2027, 1, 1)));
    }

    [Fact]
    public void Low_stock_is_measured_against_the_reorder_level()
    {
        Assert.True(WithBatches((5, 30)).IsLowStock);
        Assert.False(WithBatches((25, 30)).IsLowStock);
    }

    [Fact]
    public void Refuses_to_dispense_more_than_is_available()
    {
        var medicine = WithBatches((5, 30));
        var exception = Assert.Throws<DomainException>(() => medicine.Dispense(6, new DateOnly(2027, 1, 1)));
        Assert.Equal("INSUFFICIENT_STOCK", exception.Code);
    }
}

public class LabOrderWorkflowTests
{
    private static LabOrder OrderWithItems(int items)
    {
        var order = new LabOrder();
        for (var i = 0; i < items; i++)
            order.Items.Add(new LabOrderItem { LabOrderId = order.Id, LabTest = new LabTest { Code = $"T{i}", Name = $"Test {i}" } });
        return order;
    }

    [Fact]
    public void An_order_cannot_be_approved_before_it_is_ready()
    {
        var order = OrderWithItems(1);
        Assert.Throws<DomainException>(() => order.Approve(Guid.NewGuid()));
    }

    [Fact]
    public void Results_are_required_before_an_order_can_be_marked_ready()
    {
        var order = OrderWithItems(1);
        order.CollectSample();
        Assert.Throws<DomainException>(() => order.MarkResultReady());
    }

    [Fact]
    public void Every_ordered_test_needs_a_result_before_approval()
    {
        var order = OrderWithItems(2);
        order.CollectSample();
        var first = order.Items.First();
        order.Results.Add(LabResult.Record(first, "14.2", Guid.NewGuid()));
        order.MarkResultReady();

        Assert.Throws<DomainException>(() => order.Approve(Guid.NewGuid()));
    }

    [Fact]
    public void A_complete_order_can_be_approved_once()
    {
        var order = OrderWithItems(1);
        order.CollectSample();
        order.Results.Add(LabResult.Record(order.Items.First(), "14.2", Guid.NewGuid()));
        order.MarkResultReady();

        var approver = Guid.NewGuid();
        order.Approve(approver);

        Assert.Equal(LabOrderStatus.Approved, order.Status);
        Assert.Equal(approver, order.ApprovedById);
        Assert.Throws<DomainException>(() => order.Approve(Guid.NewGuid()));
    }
}

public class PermissionMatrixTests
{
    [Fact]
    public void All_nine_roles_have_permissions_defined()
    {
        Assert.Equal(9, Enum.GetValues<Role>().Length);
        foreach (var role in Enum.GetValues<Role>())
            Assert.NotEmpty(Application.Common.Permissions.For(role));
    }

    [Fact]
    public void Only_the_platform_admin_can_manage_hospitals()
    {
        foreach (var role in Enum.GetValues<Role>().Where(r => r != Role.SuperAdmin))
            Assert.False(Application.Common.Permissions.Allows(role, Application.Common.Permissions.HospitalsManage));
    }

    [Fact]
    public void Patients_cannot_write_clinical_notes_or_dispense_medicine()
    {
        Assert.False(Application.Common.Permissions.Allows(Role.Patient, Application.Common.Permissions.EmrWrite));
        Assert.False(Application.Common.Permissions.Allows(Role.Patient, Application.Common.Permissions.PharmacyWrite));
        Assert.False(Application.Common.Permissions.Allows(Role.Patient, Application.Common.Permissions.BillingWrite));
    }

    [Fact]
    public void Lab_approval_is_restricted_to_lab_staff()
    {
        Assert.True(Application.Common.Permissions.Allows(Role.LabTechnician, Application.Common.Permissions.LabApprove));
        Assert.False(Application.Common.Permissions.Allows(Role.Doctor, Application.Common.Permissions.LabApprove));
        Assert.False(Application.Common.Permissions.Allows(Role.Receptionist, Application.Common.Permissions.LabApprove));
    }
}
