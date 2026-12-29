using MedCore.Application.Abstractions;
using MedCore.Application.Common;
using MedCore.Application.Dtos;
using MedCore.Application.Repositories;
using MedCore.Domain;
using MedCore.Domain.Entities;
using MedCore.Domain.Exceptions;
using Microsoft.Extensions.Logging;

namespace MedCore.Application.Services;

/// <summary>
/// Registration, login, token rotation and the two verification channels.
/// Refresh tokens are opaque random strings; only their SHA-256 hash is stored,
/// and rotating one invalidates it so a stolen copy cannot be replayed.
/// </summary>
public class AuthService(
    IUserRepository users,
    IRefreshTokenRepository refreshTokens,
    IOtpRepository otps,
    IHospitalRepository hospitals,
    IPasswordHasher hasher,
    ITokenService tokens,
    IOtpGenerator otpGenerator,
    IEmailSender emailSender,
    ISmsSender smsSender,
    IClock clock,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    ILogger<AuthService> logger)
{
    private const int MaxFailedAttempts = 5;
    private static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan OtpLifetime = TimeSpan.FromMinutes(10);

    public async Task<UserProfileDto> RegisterAsync(RegisterRequest request, CancellationToken ct = default)
    {
        var email = Normalise(request.Email);
        if (await users.EmailExistsAsync(email, ct))
            throw DomainException.Conflict("EMAIL_TAKEN", "An account with this email already exists.");

        var user = new User
        {
            Email = email,
            Phone = request.Phone,
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            PasswordHash = hasher.Hash(request.Password),
            Role = Role.Patient
        };

        await users.AddAsync(user, ct);
        await unitOfWork.SaveChangesAsync(ct);

        await IssueOtpAsync(user, OtpPurpose.EmailVerification, ct);
        logger.LogInformation("Registered account {UserId} with role {Role}", user.Id, user.Role);

        return await BuildProfileAsync(user, ct);
    }

    public async Task<AuthResult> LoginAsync(LoginRequest request, string? ip, string? userAgent, CancellationToken ct = default)
    {
        var email = Normalise(request.Email);
        var user = await users.FindByEmailAsync(email, ct);

        // Always run a hash comparison so a missing account and a wrong password
        // take the same time and cannot be told apart by an attacker.
        var passwordOk = user is not null && hasher.Verify(request.Password, user.PasswordHash);

        if (user is null || !passwordOk)
        {
            if (user is not null) await RegisterFailedAttemptAsync(user, ct);
            throw new DomainException("INVALID_CREDENTIALS", "Email or password is incorrect.", 401);
        }

        var now = clock.UtcNow;
        if (!user.IsActive || user.DeletedAt is not null)
            throw new DomainException("ACCOUNT_DISABLED", "This account has been disabled.", 403);

        if (user.LockedUntil is not null && user.LockedUntil > now)
            throw new DomainException("ACCOUNT_LOCKED", "Too many failed attempts. Try again in a few minutes.", 423);

        user.FailedLoginCount = 0;
        user.LockedUntil = null;
        user.LastLoginAt = now;

        var deviceId = ResolveDeviceId(request.DeviceId, userAgent, ip);
        var result = await IssueTokensAsync(user, deviceId, userAgent, ip, ct);

        await unitOfWork.SaveChangesAsync(ct);
        logger.LogInformation("Login succeeded for {UserId} on device {DeviceId}", user.Id, deviceId);
        return result;
    }

    public async Task<AuthResult> RefreshAsync(string refreshToken, string? deviceId, string? userAgent, string? ip, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
            throw new DomainException("INVALID_REFRESH_TOKEN", "A refresh token is required.", 401);

        var hash = tokens.HashRefreshToken(refreshToken);
        var stored = await refreshTokens.FindByHashAsync(hash, ct);

        if (stored is null)
            throw new DomainException("INVALID_REFRESH_TOKEN", "The refresh token is not valid.", 401);

        var now = clock.UtcNow;

        // A token that was already rotated is being replayed: assume theft and
        // kill every session on that device.
        if (stored.RevokedAt is not null)
        {
            await refreshTokens.RevokeFamilyAsync(stored.UserId, stored.DeviceId, now, ct);
            await unitOfWork.SaveChangesAsync(ct);
            logger.LogWarning("Refresh token reuse detected for user {UserId} on device {DeviceId}", stored.UserId, stored.DeviceId);
            throw new DomainException("REFRESH_TOKEN_REUSED", "This session was already refreshed. Please sign in again.", 401);
        }

        if (stored.ExpiresAt <= now)
            throw new DomainException("REFRESH_TOKEN_EXPIRED", "The session has expired. Please sign in again.", 401);

        var user = await users.FindAsync(stored.UserId, ct)
            ?? throw new DomainException("INVALID_REFRESH_TOKEN", "The account no longer exists.", 401);

        if (!user.IsActive || user.DeletedAt is not null)
            throw new DomainException("ACCOUNT_DISABLED", "This account has been disabled.", 403);

        var newToken = tokens.CreateRefreshToken();
        var newHash = tokens.HashRefreshToken(newToken);

        stored.RevokedAt = now;
        stored.ReplacedByHash = newHash;

        var device = string.IsNullOrWhiteSpace(deviceId) ? stored.DeviceId : deviceId;
        var refresh = new RefreshToken
        {
            UserId = user.Id,
            TokenHash = newHash,
            DeviceId = device,
            UserAgent = userAgent,
            Ip = ip,
            ExpiresAt = now.AddDays(tokens.RefreshTokenDays)
        };
        await refreshTokens.AddAsync(refresh, ct);
        await unitOfWork.SaveChangesAsync(ct);

        var accessToken = tokens.CreateAccessToken(user.Id, user.Email, user.FullName, user.Role, user.HospitalId, device);
        return new AuthResult(accessToken, tokens.AccessTokenSeconds, newToken, await BuildProfileAsync(user, ct));
    }

    public async Task LogoutAsync(string? refreshToken, bool allDevices, CancellationToken ct = default)
    {
        var now = clock.UtcNow;
        var userId = currentUser.UserId;

        if (allDevices && userId is not null)
        {
            await refreshTokens.RevokeAllAsync(userId.Value, now, ct);
            await unitOfWork.SaveChangesAsync(ct);
            return;
        }

        if (string.IsNullOrWhiteSpace(refreshToken)) return;

        var stored = await refreshTokens.FindByHashAsync(tokens.HashRefreshToken(refreshToken), ct);
        if (stored is null || stored.RevokedAt is not null) return;

        stored.RevokedAt = now;
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task VerifyEmailAsync(VerifyEmailRequest request, CancellationToken ct = default)
    {
        var user = await RequireUserByEmailAsync(request.Email, ct);
        await ConsumeOtpAsync(user, OtpPurpose.EmailVerification, request.Code, ct);

        user.EmailVerifiedAt = clock.UtcNow;
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task ResendEmailVerificationAsync(string emailAddress, CancellationToken ct = default)
    {
        var user = await RequireUserByEmailAsync(emailAddress, ct);
        if (user.EmailVerifiedAt is not null) return;
        await IssueOtpAsync(user, OtpPurpose.EmailVerification, ct);
    }

    public async Task ForgotPasswordAsync(ForgotPasswordRequest request, CancellationToken ct = default)
    {
        var user = await users.FindByEmailAsync(Normalise(request.Email), ct);
        // Do not reveal whether the address exists.
        if (user is null || !user.IsActive) return;
        await IssueOtpAsync(user, OtpPurpose.PasswordReset, ct);
    }

    public async Task ResetPasswordAsync(ResetPasswordRequest request, CancellationToken ct = default)
    {
        var user = await RequireUserByEmailAsync(request.Email, ct);
        await ConsumeOtpAsync(user, OtpPurpose.PasswordReset, request.Code, ct);

        user.PasswordHash = hasher.Hash(request.NewPassword);
        user.FailedLoginCount = 0;
        user.LockedUntil = null;
        await refreshTokens.RevokeAllAsync(user.Id, clock.UtcNow, ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task ChangePasswordAsync(ChangePasswordRequest request, CancellationToken ct = default)
    {
        var userId = currentUser.RequireUserId();
        var user = await users.FindAsync(userId, ct) ?? throw DomainException.NotFound("User", userId);

        if (!hasher.Verify(request.CurrentPassword, user.PasswordHash))
            throw new DomainException("INVALID_CREDENTIALS", "The current password is incorrect.", 401);

        user.PasswordHash = hasher.Hash(request.NewPassword);
        await refreshTokens.RevokeAllAsync(user.Id, clock.UtcNow, ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task RequestPhoneOtpAsync(RequestPhoneOtpRequest request, CancellationToken ct = default)
    {
        var userId = currentUser.RequireUserId();
        var user = await users.FindAsync(userId, ct) ?? throw DomainException.NotFound("User", userId);

        user.Phone = request.Phone;
        var code = await IssueOtpAsync(user, OtpPurpose.PhoneVerification, ct);
        await unitOfWork.SaveChangesAsync(ct);

        await smsSender.SendAsync(new SmsMessage(request.Phone, $"Your MedCore verification code is {code}. It expires in 10 minutes."), ct);
    }

    public async Task VerifyPhoneAsync(VerifyPhoneRequest request, CancellationToken ct = default)
    {
        var userId = currentUser.RequireUserId();
        var user = await users.FindAsync(userId, ct) ?? throw DomainException.NotFound("User", userId);

        await ConsumeOtpAsync(user, OtpPurpose.PhoneVerification, request.Code, ct);
        user.PhoneVerifiedAt = clock.UtcNow;
        user.Phone = request.Phone;
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task<UserProfileDto> GetProfileAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await users.FindWithHospitalAsync(userId, ct)
            ?? throw DomainException.NotFound("User", userId);
        return await BuildProfileAsync(user, ct);
    }

    private async Task<AuthResult> IssueTokensAsync(User user, string deviceId, string? userAgent, string? ip, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var refreshToken = tokens.CreateRefreshToken();

        await refreshTokens.AddAsync(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = tokens.HashRefreshToken(refreshToken),
            DeviceId = deviceId,
            UserAgent = userAgent,
            Ip = ip,
            ExpiresAt = now.AddDays(tokens.RefreshTokenDays)
        }, ct);

        var accessToken = tokens.CreateAccessToken(user.Id, user.Email, user.FullName, user.Role, user.HospitalId, deviceId);
        return new AuthResult(accessToken, tokens.AccessTokenSeconds, refreshToken, await BuildProfileAsync(user, ct));
    }

    private async Task<string> IssueOtpAsync(User user, OtpPurpose purpose, CancellationToken ct)
    {
        var now = clock.UtcNow;

        var previous = await otps.FindLatestActiveAsync(user.Id, purpose, now, ct);
        if (previous is not null) previous.ConsumedAt = now;

        var code = otpGenerator.CreateCode();
        await otps.AddAsync(new OtpToken
        {
            UserId = user.Id,
            Purpose = purpose,
            CodeHash = otpGenerator.Hash(code, user.Id, purpose),
            ExpiresAt = now.Add(OtpLifetime)
        }, ct);

        await unitOfWork.SaveChangesAsync(ct);

        if (purpose == OtpPurpose.PhoneVerification) return code;

        var subject = purpose == OtpPurpose.PasswordReset ? "Reset your MedCore password" : "Verify your MedCore email";
        var action = purpose == OtpPurpose.PasswordReset ? "reset your password" : "verify your email address";
        await emailSender.SendAsync(new EmailMessage(
            user.Email,
            subject,
            $"<p>Hello {user.FirstName},</p><p>Use the code below to {action}. It expires in 10 minutes.</p>" +
            $"<p style=\"font-size:24px;letter-spacing:6px;font-weight:600\">{code}</p>" +
            "<p>If you did not request this, you can ignore this email.</p>",
            $"Hello {user.FirstName},\n\nUse this code to {action}: {code}\nIt expires in 10 minutes."), ct);

        return code;
    }

    private async Task ConsumeOtpAsync(User user, OtpPurpose purpose, string code, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var token = await otps.FindLatestActiveAsync(user.Id, purpose, now, ct);
        if (token is null)
            throw new DomainException("OTP_EXPIRED", "That code has expired. Request a new one.", 400);

        token.Attempts++;
        if (!otpGenerator.Matches(code, user.Id, purpose, token.CodeHash))
        {
            await unitOfWork.SaveChangesAsync(ct);
            throw new DomainException("OTP_INVALID", "That code is not correct.", 400);
        }

        token.ConsumedAt = now;
        await unitOfWork.SaveChangesAsync(ct);
    }

    private async Task RegisterFailedAttemptAsync(User user, CancellationToken ct)
    {
        user.FailedLoginCount++;
        if (user.FailedLoginCount >= MaxFailedAttempts)
        {
            user.LockedUntil = clock.UtcNow.Add(LockDuration);
            user.FailedLoginCount = 0;
            logger.LogWarning("Account {UserId} locked after repeated failed logins", user.Id);
        }
        await unitOfWork.SaveChangesAsync(ct);
    }

    private async Task<User> RequireUserByEmailAsync(string emailAddress, CancellationToken ct) =>
        await users.FindByEmailAsync(Normalise(emailAddress), ct)
        ?? throw DomainException.NotFound("Account", emailAddress);

    private async Task<UserProfileDto> BuildProfileAsync(User user, CancellationToken ct)
    {
        var hospitalName = user.Hospital?.Name;
        if (hospitalName is null && user.HospitalId is not null)
        {
            var hospital = await hospitals.FindAsync(user.HospitalId.Value, ct);
            hospitalName = hospital?.Name;
        }

        return new UserProfileDto(
            user.Id,
            user.Email,
            user.FullName,
            user.Role,
            user.HospitalId,
            hospitalName,
            user.EmailVerifiedAt is not null,
            user.PhoneVerifiedAt is not null,
            Permissions.For(user.Role).ToArray());
    }

    private static string Normalise(string email) => email.Trim().ToLowerInvariant();

    private static string ResolveDeviceId(string? requested, string? userAgent, string? ip)
    {
        if (!string.IsNullOrWhiteSpace(requested)) return requested.Trim()[..Math.Min(requested.Trim().Length, 64)];
        var seed = $"{userAgent}|{ip}";
        var bytes = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(seed));
        return Convert.ToHexString(bytes)[..16].ToLowerInvariant();
    }
}
