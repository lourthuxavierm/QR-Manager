using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace QrManager.Application.Services.Webhooks;

/// <summary>
/// <c>t=1766556000,v1=hex</c>: HMAC-SHA256 of "timestamp.body" with the signing secret. The timestamp lets the receiver
/// refuse old copies of a request. For a day after a rotation there are two v1 values, one for each secret.
/// </summary>
public static class WebhookSignature
{
    public const string Header = "QrManager-Signature";

    public static string Create(IEnumerable<string> secrets, string body, DateTimeOffset now)
    {
        var timestamp = now.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        return $"t={timestamp}," + string.Join(',', secrets.Select(s => "v1=" + Sign(s, timestamp, body)));
    }

    private static string Sign(string secret, string timestamp, string body) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{timestamp}.{body}")));
}
