using System.Security.Cryptography;
using System.Text;

namespace GigGate.Api.Application;

public sealed record WebhookSecret(string Value);

/// <summary>
/// Header format: <c>t=&lt;unix seconds&gt;,v1=&lt;hex HMAC-SHA256&gt;</c> over <c>"&lt;t&gt;." + raw body bytes</c>.
/// The timestamp is inside the signed material, so an old capture cannot be replayed later.
/// </summary>
public static class WebhookSignature
{
    public static readonly TimeSpan Tolerance = TimeSpan.FromMinutes(5);

    public static string Header(string secret, DateTimeOffset at, ReadOnlySpan<byte> body)
    {
        var t = at.ToUnixTimeSeconds();
        return $"t={t},v1={Convert.ToHexString(Compute(secret, t, body)).ToLowerInvariant()}";
    }

    public static bool Verify(string secret, string? header, ReadOnlySpan<byte> body, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(header)) return false;

        long? t = null;
        string? v1 = null;
        foreach (var part in header.Split(','))
        {
            var kv = part.Split('=', 2);
            if (kv.Length != 2) continue;
            if (kv[0].Trim() == "t" && long.TryParse(kv[1], out var parsed)) t = parsed;
            else if (kv[0].Trim() == "v1") v1 = kv[1].Trim();
        }
        if (t is null || v1 is null) return false;

        var age = now - DateTimeOffset.FromUnixTimeSeconds(t.Value);
        if (age.Duration() > Tolerance) return false;

        byte[] provided;
        try { provided = Convert.FromHexString(v1); }
        catch (FormatException) { return false; }

        return CryptographicOperations.FixedTimeEquals(Compute(secret, t.Value, body), provided);
    }

    private static byte[] Compute(string secret, long t, ReadOnlySpan<byte> body)
    {
        var prefix = Encoding.UTF8.GetBytes($"{t}.");
        var message = new byte[prefix.Length + body.Length];
        prefix.CopyTo(message, 0);
        body.CopyTo(message.AsSpan(prefix.Length));
        return HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), message);
    }
}
