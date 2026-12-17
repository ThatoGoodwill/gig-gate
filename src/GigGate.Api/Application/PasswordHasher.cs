using System.Security.Cryptography;

namespace GigGate.Api.Application;

/// <summary>
/// PBKDF2-HMAC-SHA256 with a random salt per password (NFR-006).
/// Stored as <c>v1.&lt;iterations&gt;.&lt;salt&gt;.&lt;hash&gt;</c>, so the cost can be raised later and old hashes still verify.
/// </summary>
public sealed class PasswordHasher
{
    private const int Iterations = 600_000; // OWASP guidance for PBKDF2-HMAC-SHA256
    private const int SaltBytes = 16;
    private const int HashBytes = 32;

    /// <summary>Verified against when an email is unknown, so "no such user" costs the same time as "wrong password".</summary>
    public static readonly string DummyHash = new PasswordHasher().Hash("not-a-real-password");

    public string Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, HashBytes);
        return $"v1.{Iterations}.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(hash)}";
    }

    public bool Verify(string password, string stored)
    {
        var parts = stored.Split('.');
        if (parts.Length != 4 || parts[0] != "v1" || !int.TryParse(parts[1], out var iterations) || iterations < 1)
            return false;

        try
        {
            var salt = Convert.FromBase64String(parts[2]);
            var expected = Convert.FromBase64String(parts[3]);
            var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
