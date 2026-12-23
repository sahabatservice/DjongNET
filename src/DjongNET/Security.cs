using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace DjongNET;

/// <summary>Role based access control with wildcard permissions such as <c>posts:*</c> or <c>*</c>.</summary>
public sealed class DjongRbac
{
    private readonly Dictionary<string, HashSet<string>> _roles = new(StringComparer.OrdinalIgnoreCase);
    private readonly DjongAuth? _auth;

    /// <summary>Creates an RBAC registry. Pass the app auth helper so <see cref="Require"/> can read Bearer tokens.</summary>
    public DjongRbac(DjongAuth? auth = null) => _auth = auth;

    /// <summary>Defines or replaces a role and its permissions.</summary>
    public DjongRbac Define(string role, params string[] permissions)
    {
        _roles[role] = new HashSet<string>(permissions, StringComparer.OrdinalIgnoreCase);
        return this;
    }

    /// <summary>Returns true when the role holds the permission (exact, <c>resource:*</c> or <c>*</c>).</summary>
    public bool Can(string? role, string permission)
    {
        if (role is null || !_roles.TryGetValue(role, out var perms)) return false;
        if (perms.Contains("*") || perms.Contains(permission)) return true;
        var idx = permission.IndexOf(':');
        return idx > 0 && perms.Contains(permission[..idx] + ":*");
    }

    /// <summary>
    /// Middleware that rejects requests lacking the permission. The role comes from <c>ctx.State["role"]</c>
    /// or from the <c>role</c> claim of a valid Bearer token. Responds 401 when no role is known and 403 when the role lacks the permission.
    /// </summary>
    public DjongMiddleware Require(string permission) => async (ctx, next) =>
    {
        var role = ctx.State.TryGetValue("role", out var r) ? r as string : null;
        if (role is null && _auth is not null
            && ctx.Headers.TryGetValue("authorization", out var h)
            && h.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            var claims = _auth.VerifyToken(h["Bearer ".Length..].Trim());
            role = claims?["role"]?.GetValue<string>();
            if (claims is not null) ctx.State["user"] = claims;
        }
        if (role is null) { ctx.Json(new { ok = false, error = "Unauthorized" }, 401); return; }
        if (!Can(role, permission)) { ctx.Json(new { ok = false, error = "Forbidden" }, 403); return; }
        ctx.State["role"] = role;
        await next();
    };
}

/// <summary>RFC 6238 time based one time passwords (HMAC-SHA1 by default) and RFC 4648 Base32 helpers.</summary>
public static class DjongTotp
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    /// <summary>Generates a random Base32 secret (default 20 bytes, matching the SHA-1 block recommendation).</summary>
    public static string GenerateSecret(int bytes = 20) => Base32Encode(RandomNumberGenerator.GetBytes(bytes));

    /// <summary>Encodes bytes as unpadded Base32.</summary>
    public static string Base32Encode(byte[] data)
    {
        var sb = new StringBuilder();
        int buffer = 0, bits = 0;
        foreach (var b in data)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5) { sb.Append(Alphabet[(buffer >> (bits - 5)) & 31]); bits -= 5; }
        }
        if (bits > 0) sb.Append(Alphabet[(buffer << (5 - bits)) & 31]);
        return sb.ToString();
    }

    /// <summary>Decodes Base32 text (padding, spaces and case are ignored).</summary>
    public static byte[] Base32Decode(string text)
    {
        var clean = text.Replace("=", "").Replace(" ", "").ToUpperInvariant();
        var output = new List<byte>();
        int buffer = 0, bits = 0;
        foreach (var c in clean)
        {
            var v = Alphabet.IndexOf(c);
            if (v < 0) throw new FormatException($"Invalid Base32 character '{c}'");
            buffer = (buffer << 5) | v;
            bits += 5;
            if (bits >= 8) { output.Add((byte)((buffer >> (bits - 8)) & 0xFF)); bits -= 8; }
        }
        return output.ToArray();
    }

    /// <summary>Computes the code for a raw key at a Unix time.</summary>
    public static string CodeFromKey(byte[] key, long unixSeconds, int digits = 6, int period = 30, string algorithm = "SHA1")
    {
        var counter = unixSeconds / period;
        var msg = BitConverter.GetBytes(counter);
        if (BitConverter.IsLittleEndian) Array.Reverse(msg); // RFC 4226 requires big endian counters
        HMAC hmac = algorithm.ToUpperInvariant() switch
        {
            "SHA256" => new HMACSHA256(key),
            "SHA512" => new HMACSHA512(key),
            _ => new HMACSHA1(key),
        };
        using (hmac)
        {
            var h = hmac.ComputeHash(msg);
            var o = h[^1] & 0x0F; // dynamic truncation offset
            var bin = ((h[o] & 0x7F) << 24) | (h[o + 1] << 16) | (h[o + 2] << 8) | h[o + 3];
            var mod = 1;
            for (var i = 0; i < digits; i++) mod *= 10;
            return (bin % mod).ToString().PadLeft(digits, '0');
        }
    }

    /// <summary>Computes the code for a Base32 secret at a Unix time (defaults to now).</summary>
    public static string Generate(string base32Secret, long? unixSeconds = null, int digits = 6, int period = 30) =>
        CodeFromKey(Base32Decode(base32Secret), unixSeconds ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds(), digits, period);

    /// <summary>Verifies a code allowing <paramref name="window"/> periods of clock drift in either direction (constant time compare).</summary>
    public static bool Verify(string base32Secret, string code, long? unixSeconds = null, int window = 1, int digits = 6, int period = 30)
    {
        if (string.IsNullOrWhiteSpace(base32Secret) || string.IsNullOrEmpty(code)) return false;
        var now = unixSeconds ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        byte[] key;
        try { key = Base32Decode(base32Secret); }
        catch (FormatException) { return false; }
        for (var i = -window; i <= window; i++)
        {
            var expected = CodeFromKey(key, now + (long)i * period, digits, period);
            if (CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(code))) return true;
        }
        return false;
    }

    /// <summary>Builds an otpauth:// provisioning URI for authenticator apps.</summary>
    public static string ProvisioningUri(string issuer, string account, string base32Secret) =>
        $"otpauth://totp/{Uri.EscapeDataString(issuer)}:{Uri.EscapeDataString(account)}?secret={base32Secret}&issuer={Uri.EscapeDataString(issuer)}";
}

/// <summary>Newline delimited JSON (NDJSON) export and parse helpers for streaming-friendly data dumps.</summary>
public static class DjongNdjson
{
    /// <summary>Serializes each item as one compact JSON line terminated with a newline.</summary>
    public static string Export(IEnumerable<object?> rows)
    {
        var sb = new StringBuilder();
        foreach (var row in rows) sb.Append(JsonSerializer.Serialize(row)).Append('\n');
        return sb.ToString();
    }

    /// <summary>Parses NDJSON text into JSON nodes, skipping blank lines.</summary>
    public static List<JsonNode?> Parse(string text) =>
        text.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim())
            .Where(l => l.Length > 0)
            .Select(l => JsonNode.Parse(l))
            .ToList();

    /// <summary>Sends rows as an <c>application/x-ndjson</c> response.</summary>
    public static void Send(DjongContext ctx, IEnumerable<object?> rows) =>
        ctx.Bytes(Encoding.UTF8.GetBytes(Export(rows)), "application/x-ndjson; charset=utf-8");
}

/// <summary>Enterprise security helpers: SSRF URL validation and recursive secret redaction.</summary>
public static class DjongSecurity
{
    private static readonly string[] SensitiveKeyFragments =
    [
        "password",
        "secret",
        "token",
        "authorization",
        "cookie",
        "set-cookie",
        "api_key",
        "apikey",
        "x-api-key"
    ];

    /// <summary>
    /// Validates that <paramref name="rawUrl"/> is an absolute <c>http</c> or <c>https</c> URL pointing to a public external host.
    /// Rejects <c>localhost</c>, <c>*.local</c>, <c>0.0.0.0</c>, loopback (<c>127.0.0.0/8</c>, <c>::1</c>),
    /// RFC1918 private networks (<c>10.0.0.0/8</c>, <c>172.16.0.0/12</c>, <c>192.168.0.0/16</c>),
    /// link-local (<c>169.254.0.0/16</c>), IPv6 unique-local (<c>fc00::/7</c>), IPv6 link-local (<c>fe80::/10</c>),
    /// and IPv4-mapped IPv6 addresses.
    /// </summary>
    public static bool IsSafeExternalUrl(string rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl)) return false;
        if (!Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out var uri)) return false;
        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var host = uri.DnsSafeHost.Trim().TrimEnd('.').ToLowerInvariant();
        if (string.IsNullOrEmpty(host)) return false;
        if (host == "localhost"
            || host.EndsWith(".localhost", StringComparison.Ordinal)
            || host.EndsWith(".local", StringComparison.Ordinal)
            || host == "0.0.0.0")
        {
            return false;
        }

        var pct = host.IndexOf('%');
        var ipCandidate = pct >= 0 ? host[..pct] : host;
        if (IPAddress.TryParse(ipCandidate, out var ip))
        {
            return !IsPrivateOrReservedIp(ip);
        }

        return true;
    }

    /// <summary>Returns <see langword="true"/> if <paramref name="ip"/> falls in a private, loopback, link-local, or reserved range.</summary>
    private static bool IsPrivateOrReservedIp(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) return true;

        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = ip.GetAddressBytes();
            if (b[0] == 0) return true; // 0.0.0.0/8
            if (b[0] == 127) return true; // 127.0.0.0/8 loopback
            if (b[0] == 10) return true; // 10.0.0.0/8 RFC1918
            if (b[0] == 172 && b[1] >= 16 && b[1] <= 31) return true; // 172.16.0.0/12 RFC1918
            if (b[0] == 192 && b[1] == 168) return true; // 192.168.0.0/16 RFC1918
            if (b[0] == 169 && b[1] == 254) return true; // 169.254.0.0/16 link-local / cloud metadata
            if (b[0] == 100 && b[1] >= 64 && b[1] <= 127) return true; // 100.64.0.0/10 CGNAT
            if (b[0] >= 224) return true; // multicast & reserved
            return false;
        }

        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.IPv6Any) || ip.Equals(IPAddress.IPv6None))
                return true;

            var b = ip.GetAddressBytes();
            if ((b[0] & 0xFE) == 0xFC) return true; // fc00::/7 unique local
            if (b[0] == 0xFE && (b[1] & 0xC0) == 0x80) return true; // fe80::/10 link-local
            if (b[0] == 0xFF) return true; // ff00::/8 multicast

            // Explicit IPv4-mapped IPv6 check (::ffff:0:0/96)
            var isMappedPrefix = true;
            for (var i = 0; i < 10; i++)
            {
                if (b[i] != 0) { isMappedPrefix = false; break; }
            }
            if (isMappedPrefix && b[10] == 0xFF && b[11] == 0xFF) return true;

            return false;
        }

        return true;
    }

    /// <summary>
    /// Recursively clones <paramref name="data"/> and masks sensitive keys
    /// (<c>password</c>, <c>secret</c>, <c>token</c>, <c>authorization</c>, <c>cookie</c>,
    /// <c>set-cookie</c>, <c>api_key</c>, <c>apikey</c>, <c>x-api-key</c>) with <c>"[REDACTED]"</c>.
    /// </summary>
    public static Dictionary<string, object?> RedactSecrets(Dictionary<string, object?> data)
    {
        var result = new Dictionary<string, object?>(data.Count, data.Comparer);
        foreach (var (key, value) in data)
        {
            result[key] = IsSensitiveKey(key) ? "[REDACTED]" : RedactValue(value);
        }
        return result;
    }

    /// <summary>Returns <see langword="true"/> if <paramref name="key"/> contains any configured sensitive key fragment.</summary>
    private static bool IsSensitiveKey(string key)
    {
        foreach (var fragment in SensitiveKeyFragments)
        {
            if (key.Contains(fragment, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    /// <summary>Recursively redacts sensitive entries inside dictionaries, JSON nodes, and sequences.</summary>
    private static object? RedactValue(object? value) => value switch
    {
        null => null,
        Dictionary<string, object?> dict => RedactSecrets(dict),
        IDictionary<string, object?> objDict => RedactObjectDictionary(objDict),
        IDictionary<string, string> strDict => RedactStringDictionary(strDict),
        JsonObject jsonObj => RedactJsonObject(jsonObj),
        JsonArray jsonArr => RedactJsonArray(jsonArr),
        string s => s,
        IEnumerable<object?> seq => seq.Select(RedactValue).ToList(),
        _ => value
    };

    /// <summary>Clones an object dictionary while masking sensitive keys and nested values.</summary>
    private static Dictionary<string, object?> RedactObjectDictionary(IDictionary<string, object?> dict)
    {
        var result = new Dictionary<string, object?>(dict.Count);
        foreach (var (key, value) in dict)
        {
            result[key] = IsSensitiveKey(key) ? "[REDACTED]" : RedactValue(value);
        }
        return result;
    }

    /// <summary>Clones a string dictionary while masking sensitive keys.</summary>
    private static Dictionary<string, object?> RedactStringDictionary(IDictionary<string, string> dict)
    {
        var result = new Dictionary<string, object?>(dict.Count);
        foreach (var (key, value) in dict)
        {
            result[key] = IsSensitiveKey(key) ? "[REDACTED]" : value;
        }
        return result;
    }

    /// <summary>Clones a <see cref="JsonObject"/> while masking sensitive keys and nested structures.</summary>
    private static JsonObject RedactJsonObject(JsonObject obj)
    {
        var result = new JsonObject();
        foreach (var (key, value) in obj)
        {
            if (IsSensitiveKey(key))
                result[key] = "[REDACTED]";
            else if (value is JsonObject nestedObj)
                result[key] = RedactJsonObject(nestedObj);
            else if (value is JsonArray nestedArr)
                result[key] = RedactJsonArray(nestedArr);
            else
                result[key] = value?.DeepClone();
        }
        return result;
    }

    /// <summary>Clones a <see cref="JsonArray"/> while recursively masking sensitive fields in nested elements.</summary>
    private static JsonArray RedactJsonArray(JsonArray arr)
    {
        var result = new JsonArray();
        foreach (var item in arr)
        {
            if (item is JsonObject nestedObj)
                result.Add(RedactJsonObject(nestedObj));
            else if (item is JsonArray nestedArr)
                result.Add(RedactJsonArray(nestedArr));
            else
                result.Add(item?.DeepClone());
        }
        return result;
    }
}
