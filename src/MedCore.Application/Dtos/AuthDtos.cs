using System.ComponentModel.DataAnnotations;
using MedCore.Domain;

namespace MedCore.Application.Dtos;

public record RegisterRequest(
    [property: Required, EmailAddress] string Email,
    [property: Required, MinLength(10)] string Password,
    [property: Required, MaxLength(60)] string FirstName,
    [property: Required, MaxLength(60)] string LastName,
    [property: Phone] string? Phone);

public record LoginRequest(
    [property: Required, EmailAddress] string Email,
    [property: Required] string Password,
    string? DeviceId);

public record AuthResult(string AccessToken, int ExpiresIn, string RefreshToken, UserProfileDto User);

public record UserProfileDto(
    Guid Id,
    string Email,
    string FullName,
    Role Role,
    Guid? HospitalId,
    string? HospitalName,
    bool EmailVerified,
    bool PhoneVerified,
    IReadOnlyCollection<string> Permissions);

public record VerifyEmailRequest([property: Required, EmailAddress] string Email, [property: Required] string Code);

public record ForgotPasswordRequest([property: Required, EmailAddress] string Email);

public record ResetPasswordRequest(
    [property: Required, EmailAddress] string Email,
    [property: Required] string Code,
    [property: Required, MinLength(10)] string NewPassword);

public record ChangePasswordRequest([property: Required] string CurrentPassword, [property: Required, MinLength(10)] string NewPassword);

public record RequestPhoneOtpRequest([property: Required, Phone] string Phone);

public record VerifyPhoneRequest([property: Required, Phone] string Phone, [property: Required] string Code);

public record CreateStaffRequest(
    [property: Required, EmailAddress] string Email,
    [property: Required, MaxLength(60)] string FirstName,
    [property: Required, MaxLength(60)] string LastName,
    [property: Required] Role Role,
    [property: Phone] string? Phone,
    string? InitialPassword);
