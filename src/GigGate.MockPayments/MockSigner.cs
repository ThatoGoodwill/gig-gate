using System.Security.Cryptography;
using System.Text;

namespace GigGate.MockPayments;

/// <summary>
/// How the "provider" signs a webhook. Header: <c>t=&lt;unix seconds&gt;,v1=&lt;hex HMAC-SHA256&gt;</c>
/// over <c>"&lt;t&gt;." + raw body bytes</c>. The API has its own verifier; a test in the API test project
/// checks the two stay compatible, because a real provider and its consumer never share code.
/// </summary>
public static class MockSigner
{
    public static string Header(string secret, DateTimeOffset at, ReadOnlySpan<byte> body)
    {
        var t = at.ToUnixTimeSeconds();
        var prefix = Encoding.UTF8.GetBytes($"{t}.");
        var message = new byte[prefix.Length + body.Length];
        prefix.CopyTo(message, 0);
        body.CopyTo(message.AsSpan(prefix.Length));

        var mac = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), message);
        return $"t={t},v1={Convert.ToHexString(mac).ToLowerInvariant()}";
    }
}
