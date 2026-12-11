using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace GigGate.Api.Application;

public sealed record QrSecret(string Value);

/// <summary>
/// Payload: <c>v1.&lt;ticketId&gt;.&lt;eventId&gt;.&lt;base64url HMAC&gt;</c>. Ids only, so a photo of a ticket
/// leaks no personal data (POPIA), and it cannot be forged without the server secret (ADR 0003).
/// </summary>
public sealed class QrTicketSigner(QrSecret secret)
{
    private const string Version = "v1";

    public string Sign(Guid ticketId, Guid eventId)
    {
        var body = $"{Version}.{ticketId:N}.{eventId:N}";
        return $"{body}.{Base64Url.EncodeToString(Mac(body))}";
    }

    public bool TryVerify(string? payload, out Guid ticketId, out Guid eventId)
    {
        ticketId = default;
        eventId = default;
        if (string.IsNullOrWhiteSpace(payload) || payload.Length > 200) return false;

        var parts = payload.Split('.');
        if (parts.Length != 4 || parts[0] != Version) return false;
        if (!Guid.TryParseExact(parts[1], "N", out var t) || !Guid.TryParseExact(parts[2], "N", out var e)) return false;

        byte[] provided;
        try { provided = Base64Url.DecodeFromChars(parts[3]); }
        catch (FormatException) { return false; }

        if (!CryptographicOperations.FixedTimeEquals(Mac($"{Version}.{t:N}.{e:N}"), provided)) return false;

        ticketId = t;
        eventId = e;
        return true;
    }

    private byte[] Mac(string body) =>
        HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret.Value), Encoding.UTF8.GetBytes(body));
}
