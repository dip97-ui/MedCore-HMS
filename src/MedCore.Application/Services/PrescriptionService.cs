using MedCore.Application.Abstractions;
using MedCore.Application.Dtos;
using MedCore.Application.Repositories;
using MedCore.Domain;
using MedCore.Domain.Entities;
using MedCore.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace MedCore.Application.Services;

public class PrescriptionService(
    IPrescriptionRepository prescriptions,
    IMedicalRecordRepository records,
    IMedicineRepository medicines,
    IDoctorRepository doctors,
    IPatientRepository patients,
    IHospitalRepository hospitals,
    NotificationService notifications,
    IPrescriptionPdfGenerator pdfGenerator,
    IClock clock,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser)
{
    public async Task<PrescriptionDto> CreateAsync(CreatePrescriptionRequest request, CancellationToken ct = default)
    {
        if (currentUser.Role != Role.Doctor) throw DomainException.Forbidden("Only a doctor can issue a prescription.");

        var doctor = await doctors.FindByUserIdAsync(currentUser.RequireUserId(), ct)
            ?? throw DomainException.Forbidden("This account has no doctor profile.");

        var record = await records.Query().Include(r => r.Patient)
            .FirstOrDefaultAsync(r => r.Id == request.MedicalRecordId, ct)
            ?? throw DomainException.NotFound("Medical record", request.MedicalRecordId);

        if (record.DoctorId != doctor.Id)
            throw DomainException.Forbidden("You can only prescribe against your own encounter.");

        var prescription = new Prescription
        {
            HospitalId = record.HospitalId,
            MedicalRecordId = record.Id,
            PatientId = record.PatientId,
            DoctorId = doctor.Id,
            Instructions = request.Instructions
        };

        foreach (var item in request.Items)
        {
            Medicine? medicine = null;
            if (item.MedicineId is not null)
            {
                medicine = await medicines.FindAsync(item.MedicineId.Value, ct);
                if (medicine is null || medicine.HospitalId != record.HospitalId)
                    throw DomainException.Validation("UNKNOWN_MEDICINE", "That medicine is not in this hospital's formulary.");
            }

            prescription.Items.Add(new PrescriptionItem
            {
                PrescriptionId = prescription.Id,
                MedicineId = medicine?.Id,
                MedicineName = item.MedicineName.Trim(),
                Form = item.Form,
                Dosage = item.Dosage.Trim(),
                Frequency = item.Frequency,
                DurationDays = item.DurationDays,
                Quantity = item.Quantity,
                Instructions = item.Instructions
            });
        }

        await prescriptions.AddAsync(prescription, ct);
        await unitOfWork.SaveChangesAsync(ct);

        await notifications.NotifyRoleAsync(
            record.HospitalId, Role.Pharmacist, NotificationType.PrescriptionReady,
            "Prescription ready to dispense",
            $"A prescription for {record.Patient.FullName} is waiting at the pharmacy.",
            "Prescription", prescription.Id.ToString(), ct);

        return await MapAsync(prescription.Id, ct);
    }

    public async Task<PrescriptionDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var prescription = await LoadAsync(id, ct);

        if (currentUser.Role == Role.Patient)
        {
            var own = await patients.FindByUserIdAsync(currentUser.RequireUserId(), ct);
            if (own?.Id != prescription.PatientId) throw DomainException.Forbidden("Patients can only open their own prescriptions.");
        }
        else if (!currentUser.IsSuperAdmin && currentUser.HospitalId != prescription.HospitalId)
        {
            throw DomainException.Forbidden();
        }

        return await MapAsync(id, ct);
    }

    public async Task<(byte[] Content, string FileName)> GetPdfAsync(Guid id, CancellationToken ct = default)
    {
        var prescription = await LoadAsync(id, ct);

        if (currentUser.Role == Role.Patient)
        {
            var own = await patients.FindByUserIdAsync(currentUser.RequireUserId(), ct);
            if (own?.Id != prescription.PatientId) throw DomainException.Forbidden("Patients can only download their own prescriptions.");
        }
        else if (!currentUser.IsSuperAdmin && currentUser.HospitalId != prescription.HospitalId)
        {
            throw DomainException.Forbidden();
        }

        var hospital = await hospitals.FindAsync(prescription.HospitalId, ct)
            ?? throw DomainException.NotFound("Hospital", prescription.HospitalId);

        var address = hospital.Address is null
            ? string.Empty
            : $"{hospital.Address.Line1}, {hospital.Address.City} {hospital.Address.PostalCode}";

        var model = new PrescriptionPdfModel(
            hospital.Name,
            address,
            hospital.Phone,
            prescription.Patient.FullName,
            prescription.Patient.Mrn,
            prescription.Patient.AgeYears(DateOnly.FromDateTime(clock.UtcNow.UtcDateTime)),
            prescription.Patient.Gender.ToString(),
            prescription.Doctor.User.FullName,
            prescription.Doctor.Qualification,
            prescription.Doctor.LicenseNo,
            prescription.Doctor.SignatureUrl,
            prescription.IssuedAt,
            prescription.Instructions,
            prescription.Items.Select(i => new PrescriptionPdfLine(
                i.MedicineName, i.Form.ToString(), i.Dosage, FormatFrequency(i.Frequency),
                i.DurationDays, i.Quantity, i.Instructions)).ToList(),
            prescription.Id.ToString());

        var bytes = pdfGenerator.Generate(model);
        return (bytes, $"prescription-{prescription.Id:N}.pdf");
    }

    private static string FormatFrequency(DoseFrequency frequency) => frequency switch
    {
        DoseFrequency.OnceDaily => "OD (once daily)",
        DoseFrequency.TwiceDaily => "BD (twice daily)",
        DoseFrequency.ThriceDaily => "TDS (three times daily)",
        DoseFrequency.FourTimesDaily => "QID (four times daily)",
        DoseFrequency.WhenRequired => "SOS (when required)",
        DoseFrequency.AtBedtime => "HS (at bedtime)",
        _ => frequency.ToString()
    };

    private async Task<Prescription> LoadAsync(Guid id, CancellationToken ct) =>
        await prescriptions.Query()
            .Include(p => p.Items).Include(p => p.Patient).Include(p => p.Doctor).ThenInclude(d => d.User)
            .FirstOrDefaultAsync(p => p.Id == id, ct)
        ?? throw DomainException.NotFound("Prescription", id);

    private async Task<PrescriptionDto> MapAsync(Guid id, CancellationToken ct)
    {
        var prescription = await LoadAsync(id, ct);
        return new PrescriptionDto(
            prescription.Id, prescription.MedicalRecordId, prescription.PatientId,
            prescription.Patient.FullName, prescription.Doctor.User.FullName,
            prescription.Status, prescription.IssuedAt, prescription.Instructions,
            prescription.Items.Select(i => new PrescriptionItemDto(
                i.Id, i.MedicineName, i.Form, i.Dosage, i.Frequency, i.DurationDays,
                i.Quantity, i.DispensedQuantity, i.Instructions)).ToList(),
            prescription.PdfKey is not null);
    }
}
