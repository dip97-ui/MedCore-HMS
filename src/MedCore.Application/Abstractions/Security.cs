using MedCore.Domain;

namespace MedCore.Application.Abstractions;

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string password, string hash);
}

public interface ITokenService
{
    string CreateAccessToken(Guid userId, string email, string fullName, Role role, Guid? hospitalId, string deviceId);
    string CreateRefreshToken();
    string HashRefreshToken(string token);
    int AccessTokenSeconds { get; }
    int RefreshTokenDays { get; }
}

public interface IOtpGenerator
{
    string CreateCode(int digits = 6);
    string Hash(string code, Guid userId, OtpPurpose purpose);
    bool Matches(string code, Guid userId, OtpPurpose purpose, string storedHash);
}
