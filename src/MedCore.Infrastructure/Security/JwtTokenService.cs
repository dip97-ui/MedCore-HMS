using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using MedCore.Application.Abstractions;
using MedCore.Domain;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace MedCore.Infrastructure.Security;

public class JwtTokenService : ITokenService
{
    private readonly string _secret;
    private readonly string _issuer;
    private readonly string _audience;

    public JwtTokenService(IConfiguration configuration)
    {
        _secret = configuration["Jwt:Secret"] ?? throw new InvalidOperationException("Jwt:Secret is not configured.");
        if (_secret.Length < 32) throw new InvalidOperationException("Jwt:Secret must be at least 32 characters.");
        _issuer = configuration["Jwt:Issuer"] ?? "medcore";
        _audience = configuration["Jwt:Audience"] ?? "medcore-client";
        AccessTokenSeconds = int.TryParse(configuration["Jwt:AccessTokenSeconds"], out var seconds) ? seconds : 900;
        RefreshTokenDays = int.TryParse(configuration["Jwt:RefreshTokenDays"], out var days) ? days : 7;
    }

    public int AccessTokenSeconds { get; }

    public int RefreshTokenDays { get; }

    public string CreateAccessToken(Guid userId, string email, string fullName, Role role, Guid? hospitalId, string deviceId)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, userId.ToString()),
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(JwtRegisteredClaimNames.Email, email),
            new(ClaimTypes.Email, email),
            new(ClaimTypes.Name, fullName),
            new("role", role.ToString()),
            new(ClaimTypes.Role, role.ToString()),
            new("device_id", deviceId),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        if (hospitalId is not null)
            claims.Add(new Claim("hospital_id", hospitalId.Value.ToString()));

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_secret));
        var token = new JwtSecurityToken(
            issuer: _issuer,
            audience: _audience,
            claims: claims,
            notBefore: DateTime.UtcNow,
            expires: DateTime.UtcNow.AddSeconds(AccessTokenSeconds),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public string CreateRefreshToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));

    public string HashRefreshToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
