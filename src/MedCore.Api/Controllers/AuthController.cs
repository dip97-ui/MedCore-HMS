using MedCore.Api.Auth;
using MedCore.Application.Abstractions;
using MedCore.Application.Dtos;
using MedCore.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace MedCore.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(AuthService auth, ICurrentUser currentUser) : ControllerBase
{
    private const string RefreshCookie = "mc_refresh";

    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<UserProfileDto>> Register(RegisterRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await auth.RegisterAsync(request, ct));

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<AuthResult>> Login(LoginRequest request, CancellationToken ct)
    {
        var result = await auth.LoginAsync(request, currentUser.IpAddress, currentUser.UserAgent, ct);
        SetRefreshCookie(result.RefreshToken);
        return Ok(result);
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<AuthResult>> Refresh([FromBody] RefreshRequest? body, CancellationToken ct)
    {
        var token = Request.Cookies[RefreshCookie] ?? body?.RefreshToken;
        var result = await auth.RefreshAsync(token ?? string.Empty, body?.DeviceId, currentUser.UserAgent, currentUser.IpAddress, ct);
        SetRefreshCookie(result.RefreshToken);
        return Ok(result);
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout([FromQuery] bool allDevices, [FromBody] RefreshRequest? body, CancellationToken ct)
    {
        await auth.LogoutAsync(Request.Cookies[RefreshCookie] ?? body?.RefreshToken, allDevices, ct);
        Response.Cookies.Delete(RefreshCookie);
        return Ok(new { message = "Signed out." });
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<UserProfileDto>> Me(CancellationToken ct) =>
        Ok(await auth.GetProfileAsync(currentUser.RequireUserId(), ct));

    [HttpPost("verify-email")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> VerifyEmail(VerifyEmailRequest request, CancellationToken ct)
    {
        await auth.VerifyEmailAsync(request, ct);
        return Ok(new { message = "Email verified." });
    }

    [HttpPost("resend-verification")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> ResendVerification(ForgotPasswordRequest request, CancellationToken ct)
    {
        await auth.ResendEmailVerificationAsync(request.Email, ct);
        return Ok(new { message = "If that account exists, a new code has been sent." });
    }

    [HttpPost("forgot-password")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordRequest request, CancellationToken ct)
    {
        await auth.ForgotPasswordAsync(request, ct);
        return Ok(new { message = "If that account exists, a reset code has been sent." });
    }

    [HttpPost("reset-password")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest request, CancellationToken ct)
    {
        await auth.ResetPasswordAsync(request, ct);
        return Ok(new { message = "Password updated. Please sign in again." });
    }

    [HttpPost("change-password")]
    [Authorize]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, CancellationToken ct)
    {
        await auth.ChangePasswordAsync(request, ct);
        return Ok(new { message = "Password updated." });
    }

    [HttpPost("verify-phone/request")]
    [Authorize]
    public async Task<IActionResult> RequestPhoneOtp(RequestPhoneOtpRequest request, CancellationToken ct)
    {
        await auth.RequestPhoneOtpAsync(request, ct);
        return Ok(new { message = "A verification code has been sent by SMS." });
    }

    [HttpPost("verify-phone")]
    [Authorize]
    public async Task<IActionResult> VerifyPhone(VerifyPhoneRequest request, CancellationToken ct)
    {
        await auth.VerifyPhoneAsync(request, ct);
        return Ok(new { message = "Phone verified." });
    }

    private void SetRefreshCookie(string token)
    {
        Response.Cookies.Append(RefreshCookie, token, new CookieOptions
        {
            HttpOnly = true,
            Secure = Request.IsHttps,
            SameSite = SameSiteMode.Strict,
            Path = "/api/auth",
            Expires = DateTimeOffset.UtcNow.AddDays(7)
        });
    }
}

public record RefreshRequest(string? RefreshToken, string? DeviceId);
