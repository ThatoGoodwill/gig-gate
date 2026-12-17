using System.Security.Claims;
using System.Text;
using GigGate.Api.Domain;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace GigGate.Api.Application;

public sealed record JwtSettings(string Secret, string Issuer, string Audience, TimeSpan Lifetime);

/// <summary>
/// Signed access tokens. They carry only who the user is (sub, email) and deliberately NOT their event roles:
/// roles live in the database and are checked on every request, so removing someone from an event takes effect at once.
/// </summary>
public sealed class TokenService(JwtSettings settings, TimeProvider clock)
{
    public string Create(User user)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var descriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(new[] { new Claim("sub", user.Id.ToString()), new Claim("email", user.Email) }),
            Issuer = settings.Issuer,
            Audience = settings.Audience,
            NotBefore = now,
            IssuedAt = now,
            Expires = now.Add(settings.Lifetime),
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.Secret)), SecurityAlgorithms.HmacSha256),
        };
        return new JsonWebTokenHandler().CreateToken(descriptor);
    }
}
