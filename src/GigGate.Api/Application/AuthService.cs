using System.Net.Mail;
using GigGate.Api.Domain;
using GigGate.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace GigGate.Api.Application;

public sealed record RegisterRequest(string? Email, string? DisplayName, string? Password);
public sealed record LoginRequest(string? Email, string? Password);
public sealed record AuthSession(string Token, Guid UserId, string DisplayName);

public sealed class AuthService(GigGateDb db, PasswordHasher hasher, TokenService tokens, TimeProvider clock)
{
    public async Task<Result<AuthSession>> RegisterAsync(RegisterRequest req, CancellationToken ct = default)
    {
        var email = Normalise(req.Email);
        if (email is null || !IsValidEmail(email))
            return Result<AuthSession>.Fail(FailureKind.Validation, "A valid email address is required.");

        var name = req.DisplayName?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 80)
            return Result<AuthSession>.Fail(FailureKind.Validation, "displayName is required (max 80 characters).");

        if (req.Password is null || req.Password.Length < 8 || req.Password.Length > 128)
            return Result<AuthSession>.Fail(FailureKind.Validation, "The password must be 8 to 128 characters.");

        var user = new User
        {
            Email = email,
            DisplayName = name,
            PasswordHash = hasher.Hash(req.Password),
            CreatedAt = clock.GetUtcNow(),
        };

        try
        {
            db.Users.Add(user);
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // The unique index is the real guard; a pre-check would race.
            return Result<AuthSession>.Fail(FailureKind.Conflict, "An account with that email already exists.");
        }

        return Result<AuthSession>.Success(new AuthSession(tokens.Create(user), user.Id, user.DisplayName));
    }

    public async Task<Result<AuthSession>> LoginAsync(LoginRequest req, CancellationToken ct = default)
    {
        var email = Normalise(req.Email);
        var user = email is null ? null : await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Email == email, ct);

        // Always do one hash verification, so response time does not reveal whether the email exists.
        var passwordOk = hasher.Verify(req.Password ?? "", user?.PasswordHash ?? PasswordHasher.DummyHash);

        if (user is null || !passwordOk)
            return Result<AuthSession>.Fail(FailureKind.Unauthorized, "Incorrect email or password.");

        return Result<AuthSession>.Success(new AuthSession(tokens.Create(user), user.Id, user.DisplayName));
    }

    private static string? Normalise(string? email) => string.IsNullOrWhiteSpace(email) ? null : email.Trim().ToLowerInvariant();

    private static bool IsValidEmail(string email) =>
        email.Length <= 254 && MailAddress.TryCreate(email, out var parsed) && parsed.Address == email;
}
