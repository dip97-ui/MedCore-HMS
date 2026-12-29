using System.Net;
using Xunit;

namespace MedCore.IntegrationTests;

public class BillingTests(MedCoreApiFactory factory) : IClassFixture<MedCoreApiFactory>
{
    [Fact]
    public async Task Invoice_totals_always_match_their_line_items()
    {
        var reception = await ApiClient.LoginAsync(factory, "reception.sunrise@medcore.local");
        var patient = await reception.FirstPatientAsync();

        var (status, body) = await reception.PostAsync<InvoiceResponse>("/api/invoices", new
        {
            patientId = patient.Id,
            items = new object[]
            {
                new { category = "Consultation", description = "Consultation - Cardiology", quantity = 1, unitPrice = 900m },
                new { category = "Laboratory", description = "Haemoglobin", quantity = 2, unitPrice = 250m }
            },
            discount = 100m,
            tax = 50m
        });

        Assert.Equal(HttpStatusCode.Created, status);
        var invoice = body!.Data!;

        Assert.Equal(1400m, invoice.Subtotal);
        Assert.Equal(1350m, invoice.Total);
        Assert.Equal(invoice.Items.Sum(i => i.LineTotal), invoice.Subtotal);
        Assert.Equal(invoice.Subtotal - invoice.Discount + invoice.Tax, invoice.Total);
    }

    [Fact]
    public async Task A_draft_invoice_cannot_take_payment_and_must_be_issued_first()
    {
        var reception = await ApiClient.LoginAsync(factory, "reception.sunrise@medcore.local");
        var patient = await reception.FirstPatientAsync();

        var created = await reception.PostAsync<InvoiceResponse>("/api/invoices", new
        {
            patientId = patient.Id,
            items = new[] { new { category = "Consultation", description = "Consultation", quantity = 1, unitPrice = 500m } }
        });

        var draftPayment = await reception.PostAsync<object>($"/api/invoices/{created.Body!.Data!.Id}/payments",
            new { provider = "Cash", amount = 100m });
        Assert.Equal(HttpStatusCode.Conflict, draftPayment.Status);

        var issued = await reception.PostAsync<InvoiceResponse>($"/api/invoices/{created.Body.Data.Id}/issue", new { });
        Assert.Equal(HttpStatusCode.OK, issued.Status);
        Assert.Equal(Domain.InvoiceStatus.Issued, issued.Body!.Data!.Status);
    }

    [Fact]
    public async Task Payments_move_the_invoice_to_paid_and_an_overpayment_is_refused()
    {
        var reception = await ApiClient.LoginAsync(factory, "reception.sunrise@medcore.local");
        var patient = await reception.FirstPatientAsync();

        var created = await reception.PostAsync<InvoiceResponse>("/api/invoices", new
        {
            patientId = patient.Id,
            items = new[] { new { category = "Procedure", description = "Wound dressing", quantity = 1, unitPrice = 800m } }
        });
        var invoiceId = created.Body!.Data!.Id;
        await reception.PostAsync<InvoiceResponse>($"/api/invoices/{invoiceId}/issue", new { });

        var partial = await reception.PostAsync<InvoiceResponse>($"/api/invoices/{invoiceId}/payments",
            new { provider = "Cash", amount = 300m });
        Assert.Equal(HttpStatusCode.OK, partial.Status);
        Assert.Equal(Domain.InvoiceStatus.PartiallyPaid, partial.Body!.Data!.Status);
        Assert.Equal(500m, partial.Body.Data.Balance);

        var overpayment = await reception.PostAsync<object>($"/api/invoices/{invoiceId}/payments",
            new { provider = "Cash", amount = 900m });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, overpayment.Status);

        var rest = await reception.PostAsync<InvoiceResponse>($"/api/invoices/{invoiceId}/payments",
            new { provider = "Cash", amount = 500m });
        Assert.Equal(Domain.InvoiceStatus.Paid, rest.Body!.Data!.Status);
        Assert.Equal(0m, rest.Body.Data.Balance);
    }

    [Fact]
    public async Task An_appointment_cannot_be_invoiced_twice()
    {
        var reception = await ApiClient.LoginAsync(factory, "reception.sunrise@medcore.local");
        var doctor = await reception.FirstDoctorAsync();
        var patient = await reception.FirstPatientAsync();
        var appointment = await reception.BookAsync(patient.Id, doctor.Id, TestData.FreeSlot(37, 9));

        var first = await reception.PostAsync<InvoiceResponse>("/api/invoices", new
        {
            patientId = patient.Id,
            appointmentId = appointment.Id,
            items = new[] { new { category = "Consultation", description = "Consultation", quantity = 1, unitPrice = 600m } }
        });
        Assert.Equal(HttpStatusCode.Created, first.Status);

        var second = await reception.PostAsync<object>("/api/invoices", new
        {
            patientId = patient.Id,
            appointmentId = appointment.Id,
            items = new[] { new { category = "Consultation", description = "Consultation", quantity = 1, unitPrice = 600m } }
        });
        Assert.Equal(HttpStatusCode.Conflict, second.Status);
    }
}
