using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;

namespace DjongNET;

/// <summary>Options for <see cref="DjongMiddlewares.Cors"/>.</summary>
public sealed class DjongCorsOptions
{
    /// <summary>Allowed origins. <c>*</c> allows any origin.</summary>
    public string[] Origins { get; init; } = ["*"];

    /// <summary>Allowed methods sent on preflight.</summary>
    public string Methods { get; init; } = "GET,POST,PUT,PATCH,DELETE,OPTIONS";

    /// <summary>Allowed request headers sent on preflight.</summary>
    public string Headers { get; init; } = "content-type,authorization,x-csrf-token";

    /// <summary>Preflight cache lifetime in seconds.</summary>
    public int MaxAgeSeconds { get; init; } = 600;
}

/// <summary>Factory for the built-in middlewares: CORS, logger, CSRF protection and rate limiting.</summary>
public static class DjongMiddlewares
{
    /// <summary>CORS middleware answering preflight (OPTIONS) requests with 204 and decorating normal responses.</summary>
    public static DjongMiddleware Cors(DjongCorsOptions? options = null)
    {
        var o = options ?? new DjongCorsOptions();
        return async (ctx, next) =>
        {
            ctx.Headers.TryGetValue("origin", out var origin);
            var any = o.Origins.Contains("*");
            string? allow = null;
            if (any) allow = "*";
            else if (origin is not null
                && origin.AsSpan().IndexOfAny('\r', '\n', '\0') < 0
                && o.Origins.Contains(origin, StringComparer.OrdinalIgnoreCase))
            {
                allow = origin;
                ctx.ResHeaders["vary"] = "Origin"; // response depends on the Origin header
            }

            if (allow is not null) ctx.ResHeaders["access-control-allow-origin"] = allow;

            if (ctx.Method == "OPTIONS" && origin is not null)
            {
                // Preflight is answered here and never reaches the router.
                ctx.ResHeaders["access-control-allow-methods"] = o.Methods;
                ctx.ResHeaders["access-control-allow-headers"] = o.Headers;
                ctx.ResHeaders["access-control-max-age"] = o.MaxAgeSeconds.ToString();
                ctx.Status = 204;
                ctx.Sent = true;
                return;
            }
            await next();
        };
    }

    /// <summary>
    /// Security headers middleware with optional Content-Security-Policy, per-request cryptographic CSP nonce
    /// (stored in <see cref="DjongContext.CspNonce"/> and <c>ctx.Items["csp_nonce"]</c>), and HSTS.
    /// </summary>
    /// <param name="csp">Optional Content-Security-Policy directive string. Use <c>{nonce}</c> as a placeholder when <paramref name="enableCspNonce"/> is enabled.</param>
    /// <param name="enableCspNonce">When <c>true</c>, generates a per-request 16-byte base64 nonce and injects it into <c>Content-Security-Policy</c>.</param>
    /// <param name="hsts">When <c>true</c>, sets <c>Strict-Transport-Security: max-age=31536000; includeSubDomains</c>.</param>
    public static DjongMiddleware SecureHeaders(string? csp = null, bool enableCspNonce = false, bool hsts = false)
    {
        return async (ctx, next) =>
        {
            string? policy = csp;
            if (enableCspNonce)
            {
                var nonce = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
                ctx.CspNonce = nonce;
                ctx.Items["csp_nonce"] = nonce;

                if (string.IsNullOrWhiteSpace(csp))
                {
                    policy = $"default-src 'self'; script-src 'self' 'nonce-{nonce}'; style-src 'self' 'nonce-{nonce}'; object-src 'none'; base-uri 'self'";
                }
                else if (csp.Contains("{nonce}", StringComparison.Ordinal))
                {
                    policy = csp.Replace("{nonce}", nonce, StringComparison.Ordinal);
                }
                else
                {
                    policy = $"{csp.TrimEnd(';')}; script-src 'self' 'nonce-{nonce}'";
                }
            }

            await next();

            ctx.ResHeaders.TryAdd("x-content-type-options", "nosniff");
            ctx.ResHeaders.TryAdd("x-frame-options", "DENY");
            ctx.ResHeaders.TryAdd("referrer-policy", "strict-origin-when-cross-origin");
            ctx.ResHeaders.TryAdd("permissions-policy", "geolocation=(), microphone=(), camera=()");
            ctx.ResHeaders.TryAdd("cross-origin-opener-policy", "same-origin");

            if (!string.IsNullOrWhiteSpace(policy))
            {
                ctx.ResHeaders["content-security-policy"] = policy;
            }
            if (hsts)
            {
                ctx.ResHeaders["strict-transport-security"] = "max-age=31536000; includeSubDomains";
            }
        };
    }

    /// <summary>
    /// Request logger writing <c>METHOD path status ms</c> lines to the given sink (defaults to the console).
    /// Sensitive query parameters and headers are automatically masked via <see cref="DjongSecurity.RedactSecrets"/>.
    /// </summary>
    public static DjongMiddleware Logger(Action<string>? sink = null, bool includeHeaders = false)
    {
        var write = sink ?? Console.WriteLine;
        return async (ctx, next) =>
        {
            var started = DateTime.UtcNow;
            await next();
            var ms = (DateTime.UtcNow - started).TotalMilliseconds;

            var target = ctx.Path;
            if (ctx.Query.Count > 0)
            {
                var queryDict = new Dictionary<string, object?>(ctx.Query.Count, StringComparer.OrdinalIgnoreCase);
                foreach (var kv in ctx.Query) queryDict[kv.Key] = kv.Value;
                var safeQuery = DjongSecurity.RedactSecrets(queryDict);
                target += "?" + string.Join("&", safeQuery.Select(kv => $"{kv.Key}={kv.Value}"));
            }

            if (includeHeaders && ctx.Headers.Count > 0)
            {
                var headerDict = new Dictionary<string, object?>(ctx.Headers.Count, StringComparer.OrdinalIgnoreCase);
                foreach (var kv in ctx.Headers) headerDict[kv.Key] = kv.Value;
                var safeHeaders = DjongSecurity.RedactSecrets(headerDict);
                write($"{ctx.Method} {target} {ctx.Status} {ms:0.0}ms headers={JsonSerializer.Serialize(safeHeaders)}");
            }
            else
            {
                write($"{ctx.Method} {target} {ctx.Status} {ms:0.0}ms");
            }
        };
    }

    /// <summary>
    /// Double submit cookie CSRF protection. Safe methods receive a <c>djong_csrf</c> cookie; unsafe methods must echo it in the
    /// <c>x-csrf-token</c> header. Requests authenticated with an Authorization header are exempt because browsers do not attach those automatically.
    /// </summary>
    public static DjongMiddleware CsrfProtection()
    {
        return async (ctx, next) =>
        {
            var cookie = ReadCookie(ctx, "djong_csrf");
            var safe = ctx.Method is "GET" or "HEAD" or "OPTIONS";
            if (!safe && !ctx.Headers.ContainsKey("authorization"))
            {
                ctx.Headers.TryGetValue("x-csrf-token", out var header);
                var ok = !string.IsNullOrEmpty(cookie) && !string.IsNullOrEmpty(header)
                    && CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(cookie), System.Text.Encoding.UTF8.GetBytes(header));
                if (!ok) { ctx.Json(new { ok = false, error = "CSRF token missing or invalid" }, 403); return; }
            }
            if (string.IsNullOrEmpty(cookie))
            {
                var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
                ctx.ResHeaders["set-cookie"] = $"djong_csrf={token}; Path=/; SameSite=Strict";
            }
            await next();
        };
    }

    /// <summary>Reads the value of the named cookie from the request <c>Cookie</c> header, or <see langword="null"/> if absent.</summary>
    private static string? ReadCookie(DjongContext ctx, string name)
    {
        if (!ctx.Headers.TryGetValue("cookie", out var raw)) return null;
        foreach (var part in raw.Split(';'))
        {
            var kv = part.Trim().Split('=', 2);
            if (kv.Length == 2 && kv[0] == name) return kv[1];
        }
        return null;
    }

    /// <summary>Fixed window per-client rate limiter. Excess requests receive 429 with a Retry-After header.</summary>
    public static DjongMiddleware RateLimit(int max = 100, int windowSeconds = 60, Func<DateTimeOffset>? clock = null)
    {
        var now = clock ?? (() => DateTimeOffset.UtcNow);
        var hits = new ConcurrentDictionary<string, (DateTimeOffset Start, int Count)>();
        return async (ctx, next) =>
        {
            var t = now();
            var entry = hits.AddOrUpdate(ctx.ClientIp,
                _ => (t, 1),
                (_, e) => (t - e.Start).TotalSeconds >= windowSeconds ? (t, 1) : (e.Start, e.Count + 1));
            ctx.ResHeaders["x-ratelimit-limit"] = max.ToString();
            ctx.ResHeaders["x-ratelimit-remaining"] = Math.Max(0, max - entry.Count).ToString();
            if (entry.Count > max)
            {
                var retry = Math.Max(1, (int)Math.Ceiling(windowSeconds - (t - entry.Start).TotalSeconds));
                ctx.ResHeaders["retry-after"] = retry.ToString();
                ctx.Json(new { ok = false, error = "Too many requests" }, 429);
                return;
            }
            await next();
        };
    }
}
