using System.ComponentModel.DataAnnotations;
using MedCore.Domain;

namespace MedCore.Application.Dtos;

public record AddressDto(string Line1, string? Line2, string City, string State, string PostalCode, string Country = "IN");

public record CreateHospitalRequest(
    [Required, MaxLength(120)] string Name,
    [Required, MaxLength(60)] string Slug,
    [Required, EmailAddress] string Email,
    [Required, Phone] string Phone,
    string? RegistrationNo,
    AddressDto? Address,
    [Required, EmailAddress] string AdminEmail,
    [Required, MaxLength(60)] string AdminFirstName,
    [Required, MaxLength(60)] string AdminLastName,
    [Required, MinLength(10)] string AdminPassword);

public record UpdateHospitalRequest(string? Name, string? Email, string? Phone, AddressDto? Address);

public record HospitalDto(
    Guid Id,
    string Name,
    string Slug,
    string Email,
    string Phone,
    HospitalStatus Status,
    string? RegistrationNo,
    DateTimeOffset? VerifiedAt,
    AddressDto? Address,
    int DepartmentCount,
    int DoctorCount);

public record CreateDepartmentRequest(
    [Required, MaxLength(80)] string Name,
    [Required, MaxLength(12)] string Code,
    string? Description);

public record UpdateDepartmentRequest(string? Name, string? Description, bool? IsActive);

public record DepartmentDto(Guid Id, string Name, string Code, string? Description, bool IsActive, int DoctorCount);

public record CreateRoomRequest(
    [Required, MaxLength(20)] string RoomNo,
    RoomType Type,
    int Capacity,
    Guid? DepartmentId,
    decimal DailyRate);

public record RoomDto(Guid Id, string RoomNo, RoomType Type, int Capacity, int OccupiedBeds, decimal DailyRate, string? Department);

public record CreateDoctorRequest(
    [Required, EmailAddress] string Email,
    [Required, MaxLength(60)] string FirstName,
    [Required, MaxLength(60)] string LastName,
    [Phone] string? Phone,
    Guid? DepartmentId,
    [Required, MaxLength(80)] string Specialisation,
    [Required, MaxLength(40)] string LicenseNo,
    [Required, MaxLength(120)] string Qualification,
    int ExperienceYears,
    decimal ConsultationFee,
    string? Bio,
    string? InitialPassword);

public record UpdateDoctorRequest(
    Guid? DepartmentId,
    string? Specialisation,
    string? Qualification,
    int? ExperienceYears,
    decimal? ConsultationFee,
    string? Bio,
    bool? IsAcceptingPatients);

public record DoctorDto(
    Guid Id,
    Guid UserId,
    string FullName,
    string Email,
    string? Phone,
    string? Department,
    Guid? DepartmentId,
    string Specialisation,
    string LicenseNo,
    string Qualification,
    int ExperienceYears,
    decimal ConsultationFee,
    bool IsAcceptingPatients);

public record AvailabilityWindowDto(int DayOfWeek, int StartMinute, int EndMinute, int SlotMinutes);

public record SetAvailabilityRequest([Required] IReadOnlyList<AvailabilityWindowDto> Windows);

public record SlotDto(DateTimeOffset Start, DateTimeOffset End, bool Available);

public record CreatePatientRequest(
    [Required, MaxLength(60)] string FirstName,
    [Required, MaxLength(60)] string LastName,
    [Required] DateOnly DateOfBirth,
    Gender Gender,
    string? BloodGroup,
    [Phone] string? Phone,
    [EmailAddress] string? Email,
    string? EmergencyName,
    string? EmergencyPhone,
    string? InsuranceProvider,
    string? InsurancePolicyNo,
    bool CreatePortalAccount = false,
    string? InitialPassword = null);

public record UpdatePatientRequest(
    string? Phone,
    string? Email,
    string? BloodGroup,
    string? EmergencyName,
    string? EmergencyPhone,
    string? InsuranceProvider,
    string? InsurancePolicyNo);

public record PatientDto(
    Guid Id,
    string Mrn,
    string FullName,
    DateOnly DateOfBirth,
    int Age,
    Gender Gender,
    string? BloodGroup,
    string? Phone,
    string? Email,
    bool HasPortalAccount);

public record PatientDetailDto(
    PatientDto Patient,
    string? EmergencyName,
    string? EmergencyPhone,
    string? InsuranceProvider,
    string? InsurancePolicyNo,
    IReadOnlyList<AllergyDto> Allergies,
    int VisitCount,
    DateTimeOffset? LastVisit);

public record AllergyDto(Guid Id, string Allergen, string? Reaction, string? Severity);

public record AddAllergyRequest([Required, MaxLength(80)] string Allergen, string? Reaction, string? Severity);
