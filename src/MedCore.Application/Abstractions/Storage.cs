namespace MedCore.Application.Abstractions;

public interface IFileStorage
{
    Task<string> SaveAsync(Stream content, string fileName, string contentType, CancellationToken ct = default);
    Task<Stream?> OpenReadAsync(string storageKey, CancellationToken ct = default);
    Task DeleteAsync(string storageKey, CancellationToken ct = default);
}

public interface IPrescriptionPdfGenerator
{
    byte[] Generate(PrescriptionPdfModel model);
}

public record PrescriptionPdfModel(
    string HospitalName,
    string HospitalAddress,
    string HospitalPhone,
    string PatientName,
    string PatientMrn,
    int PatientAge,
    string PatientGender,
    string DoctorName,
    string DoctorQualification,
    string DoctorLicenseNo,
    string? DoctorSignature,
    DateTimeOffset IssuedAt,
    string? Instructions,
    IReadOnlyList<PrescriptionPdfLine> Lines,
    string PrescriptionId);

public record PrescriptionPdfLine(
    string Medicine,
    string Form,
    string Dosage,
    string Frequency,
    int DurationDays,
    int Quantity,
    string? Instructions);
