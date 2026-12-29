using MedCore.Application.Abstractions;
using Microsoft.Extensions.Configuration;

namespace MedCore.Infrastructure.Security;

/// <summary>bcrypt with a configurable cost, defaulting to the PRD's cost 12.</summary>
public class BcryptPasswordHasher : IPasswordHasher
{
    private readonly int _workFactor;

    public BcryptPasswordHasher(IConfiguration configuration) =>
        _workFactor = int.TryParse(configuration["Security:BcryptRounds"], out var rounds) && rounds >= 10 ? rounds : 12;

    public string Hash(string password) => BCrypt.Net.BCrypt.HashPassword(password, _workFactor);

    public bool Verify(string password, string hash)
    {
        try
        {
            return BCrypt.Net.BCrypt.Verify(password, hash);
        }
        catch (BCrypt.Net.SaltParseException)
        {
            return false;
        }
    }
}
