using System.ComponentModel.DataAnnotations;
using MedCore.Domain;

namespace MedCore.Application.Dtos;

public record RegisterRequest(
    [Required, EmailAddress] string Email,
    [Required, MinLength(10)] string Password,
    [Required, MaxLength(60)] string FirstName,
    [Required, MaxLength(60)] string LastName,
    [Phone] string? Phone);

public record LoginRequest(
    [Required, EmailAddress] string Email,
    [Required] string Password,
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

public record VerifyEmailRequest([Required, EmailAddress] string Email, [Required] string Code);

public record ForgotPasswordRequest([Required, EmailAddress] string Email);

public record ResetPasswordRequest(
    [Required, EmailAddress] string Email,
    [Required] string Code,
    [Required, MinLength(10)] string NewPassword);

public record ChangePasswordRequest([Required] string CurrentPassword, [Required, MinLength(10)] string NewPassword);

public record RequestPhoneOtpRequest([Required, Phone] string Phone);

public record VerifyPhoneRequest([Required, Phone] string Phone, [Required] string Code);

public record CreateStaffRequest(
    [Required, EmailAddress] string Email,
    [Required, MaxLength(60)] string FirstName,
    [Required, MaxLength(60)] string LastName,
    [Required] Role Role,
    [Phone] string? Phone,
    string? InitialPassword);
