using System.Net.Http;
using System.Security.Cryptography;
using System.Text;

namespace DjongNET;

/// <summary>Zero-dependency HMAC-SHA256 webhook signing, replay-protected verification, and SSRF-safe delivery.</summary>
public sealed class DjongWebhooks
{
    private readonly byte[] _secret;
    private static readonly HttpClient SharedClient = new();

    /// <summary>Creates a webhook helper bound to the given shared HMAC secret.</summary>
    public DjongWebhooks(string secret)
    {
        if (string.IsNullOrEmpty(secret))
            throw new ArgumentException("Webhook secret cannot be empty.", nameof(secret));
        _secret = Encoding.UTF8.GetBytes(secret);
    }

    /// <summary>
    /// Computes a lowercase hex HMAC-SHA256 signature for <paramref name="payload"/> bound to
    /// <paramref name="timestamp"/> (defaults to current UTC Unix seconds).
    /// </summary>
    public string Sign(string payload, long? timestamp = null)
    {
        var ts = timestamp ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var signedPayload = $"{ts}.{payload}";
        using var hmac = new HMACSHA256(_secret);
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(signedPayload));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    /// <summary>
    /// Verifies an HMAC-SHA256 webhook <paramref name="signature"/> in constant time and rejects
    /// timestamps older or newer than <paramref name="maxAgeSeconds"/> to prevent replay attacks.
    /// </summary>
    public bool Verify(string payload, string signature, long timestamp, int maxAgeSeconds = 300)
    {
        if (string.IsNullOrEmpty(signature) || maxAgeSeconds < 0) return false;

        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (Math.Abs(now - timestamp) > maxAgeSeconds) return false;

        var provided = signature.StartsWith("sha256=", StringComparison.OrdinalIgnoreCase)
            ? signature["sha256=".Length..]
            : signature;
        var expected = Sign(payload, timestamp);

        var expectedBytes = Encoding.ASCII.GetBytes(expected);
        var providedBytes = Encoding.ASCII.GetBytes(provided.ToLowerInvariant());
        return expectedBytes.Length == providedBytes.Length
            && CryptographicOperations.FixedTimeEquals(expectedBytes, providedBytes);
    }

    /// <summary>
    /// Sends a signed JSON webhook POST request with <c>X-Djong-Timestamp</c> and <c>X-Djong-Signature</c> headers.
    /// Enforces <see cref="DjongSecurity.IsSafeExternalUrl"/> unless <paramref name="allowPrivateUrls"/> is <c>true</c>.
    /// </summary>
    public async Task<HttpResponseMessage> SendAsync(string url, string payload, HttpClient? client = null, bool allowPrivateUrls = false)
    {
        if (!allowPrivateUrls && !DjongSecurity.IsSafeExternalUrl(url))
            throw new InvalidOperationException($"Blocked unsafe webhook target URL: {url}");

        var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var sig = Sign(payload, ts);

        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
        request.Headers.TryAddWithoutValidation("X-Djong-Timestamp", ts.ToString());
        request.Headers.TryAddWithoutValidation("X-Djong-Signature", sig);

        var http = client ?? SharedClient;
        return await http.SendAsync(request);
    }
}
