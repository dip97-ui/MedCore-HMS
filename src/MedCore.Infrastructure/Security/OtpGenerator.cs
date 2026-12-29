using System.Security.Cryptography;
using System.Text;
using MedCore.Application.Abstractions;
using MedCore.Domain;
using Microsoft.Extensions.Configuration;

namespace MedCore.Infrastructure.Security;

/// <summary>
/// Six digit codes from a cryptographic source, stored only as a keyed hash so a
/// database dump cannot be turned into working verification codes.
/// </summary>
public class OtpGenerator : IOtpGenerator
{
    private readonly string _pepper;

    public OtpGenerator(IConfiguration configuration) =>
        _pepper = configuration["Security:OtpPepper"] ?? configuration["Jwt:Secret"] ?? "medcore-dev-otp-pepper";

    public string CreateCode(int digits = 6)
    {
        var max = (int)Math.Pow(10, digits);
        var value = RandomNumberGenerator.GetInt32(0, max);
        return value.ToString($"D{digits}");
    }

    public string Hash(string code, Guid userId, OtpPurpose purpose) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{_pepper}:{userId:N}:{purpose}:{code}")));

    public bool Matches(string code, Guid userId, OtpPurpose purpose, string storedHash) =>
        CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(Hash(code, userId, purpose)),
            Encoding.UTF8.GetBytes(storedHash));
}
