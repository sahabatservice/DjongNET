using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using DjongNET;

// DjongNET Enterprise Security Example (zero external dependencies).
// Demonstrates:
//  - DjongMiddlewares.SecureHeaders(enableCspNonce: true, hsts: true)
//  - DjongSecurity.IsSafeExternalUrl() SSRF guard
//  - DjongAuth brute-force login lockout + RevokeToken()
//  - DjongSecurity.RedactSecrets() + redacted request logging

var secret = Environment.GetEnvironmentVariable("APP_SECRET") ?? "demo-enterprise-secret-change-in-production";

// Disable default autoSecurity so SecureHeaders with CSP nonce and HSTS owns all security headers.
var app = new DjongApp("DjongNET Enterprise Security Demo", secret: secret, autoSecurity: false);

// 1. Per-request CSP nonce + HSTS + standard hardening headers.
app.Use(DjongMiddlewares.SecureHeaders(enableCspNonce: true, hsts: true));

// 2. Request logger with automatic secret redaction on query strings and headers.
var auditLogs = new ConcurrentQueue<string>();
void RecordAudit(string line)
{
    auditLogs.Enqueue(line);
    while (auditLogs.Count > 50 && auditLogs.TryDequeue(out _)) { }
}
app.Use(DjongMiddlewares.Logger(sink: RecordAudit, includeHeaders: true));

// Demo user store using PBKDF2-SHA256 password hashing.
var users = new Dictionary<string, (string PasswordHash, string Role)>(StringComparer.OrdinalIgnoreCase)
{
    ["alice"] = (app.Auth.HashPassword("CorrectHorseBatteryStaple!"), "admin")
};

const int maxLoginAttempts = 3;
const int lockoutSeconds = 60;

// Landing page rendering the per-request CSP nonce.
app.Get("/", ctx =>
{
    var nonce = WebUtility.HtmlEncode(ctx.CspNonce ?? "");
    var html =
        "<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\" />"
        + "<title>DjongNET Enterprise Security Demo</title></head><body>"
        + "<h1>DjongNET Enterprise Security Demo</h1>"
        + $"<p>Per-request CSP Nonce: <code>{nonce}</code></p>"
        + "<ul>"
        + "<li>POST /auth/login - Login with brute-force lockout (user: alice)</li>"
        + "<li>GET /auth/me - Verify Bearer token claims</li>"
        + "<li>POST /auth/logout - Revoke Bearer token via DjongAuth.RevokeToken()</li>"
        + "<li>POST /security/check-url - Validate outbound URL via DjongSecurity.IsSafeExternalUrl()</li>"
        + "<li>POST /security/redact - Redact sensitive keys via DjongSecurity.RedactSecrets()</li>"
        + "<li>GET /security/audit-logs - View recent redacted audit log lines</li>"
        + "</ul>"
        + $"<script nonce=\"{nonce}\">window.__DEMO_READY__ = true;</script>"
        + "</body></html>";

    ctx.Bytes(Encoding.UTF8.GetBytes(html), "text/html; charset=utf-8");
});

// Login endpoint with brute-force lockout and HMAC-SHA256 token signing.
app.Post("/auth/login", ctx =>
{
    var body = ctx.Body as JsonObject;
    var username = body?["username"]?.GetValue<string>()?.Trim() ?? "";
    var password = body?["password"]?.GetValue<string>() ?? "";
    var lockKey = $"{(string.IsNullOrEmpty(username) ? "anonymous" : username)}@{ctx.ClientIp}";

    if (app.Auth.IsLockedOut(lockKey))
    {
        var redacted = DjongSecurity.RedactSecrets(new Dictionary<string, object?>
        {
            ["event"] = "auth.login.blocked",
            ["username"] = username,
            ["password"] = password,
            ["ip"] = ctx.ClientIp
        });
        RecordAudit(JsonSerializer.Serialize(redacted));
        ctx.Json(new { ok = false, error = "Account temporarily locked due to repeated failed logins." }, 429);
        return;
    }

    if (!users.TryGetValue(username, out var record) || !app.Auth.VerifyPassword(password, record.PasswordHash))
    {
        var locked = app.Auth.RecordFailedLogin(lockKey, maxAttempts: maxLoginAttempts, lockoutSeconds: lockoutSeconds);
        var redacted = DjongSecurity.RedactSecrets(new Dictionary<string, object?>
        {
            ["event"] = "auth.login.failed",
            ["username"] = username,
            ["password"] = password,
            ["locked"] = locked
        });
        RecordAudit(JsonSerializer.Serialize(redacted));
        ctx.Json(new
        {
            ok = false,
            error = locked ? "Too many failed attempts; account locked." : "Invalid credentials.",
            locked
        }, locked ? 429 : 401);
        return;
    }

    app.Auth.ResetLoginAttempts(lockKey);
    var token = app.Auth.SignToken(new Dictionary<string, object?>
    {
        ["sub"] = username,
        ["role"] = record.Role
    }, ttlSeconds: 3600);

    var safeLoginEvent = DjongSecurity.RedactSecrets(new Dictionary<string, object?>
    {
        ["event"] = "auth.login.success",
        ["username"] = username,
        ["token"] = token
    });
    RecordAudit(JsonSerializer.Serialize(safeLoginEvent));

    ctx.Json(new
    {
        ok = true,
        token,
        role = record.Role,
        cspNonce = ctx.CspNonce
    });
});

// Verify Bearer token and reject revoked or expired tokens.
app.Get("/auth/me", ctx =>
{
    if (!ctx.Headers.TryGetValue("authorization", out var authHeader)
        || !authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
    {
        ctx.Json(new { ok = false, error = "Missing Bearer token." }, 401);
        return;
    }

    var token = authHeader["Bearer ".Length..].Trim();
    var claims = app.Auth.VerifyToken(token);
    if (claims is null)
    {
        ctx.Json(new { ok = false, error = "Unauthorized or token revoked." }, 401);
        return;
    }

    ctx.Json(new { ok = true, user = claims });
});

// Revoke the caller's Bearer token immediately via DjongAuth.RevokeToken().
app.Post("/auth/logout", ctx =>
{
    if (!ctx.Headers.TryGetValue("authorization", out var authHeader)
        || !authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
    {
        ctx.Json(new { ok = false, error = "Missing Bearer token." }, 400);
        return;
    }

    var token = authHeader["Bearer ".Length..].Trim();
    var claims = app.Auth.VerifyToken(token);
    if (claims is null)
    {
        ctx.Json(new { ok = false, error = "Token is already invalid or revoked." }, 401);
        return;
    }

    var revoked = app.Auth.RevokeToken(token);
    var jti = claims["jti"]?.GetValue<string>() ?? "";
    var safeRevokeEvent = DjongSecurity.RedactSecrets(new Dictionary<string, object?>
    {
        ["event"] = "auth.token.revoked",
        ["jti"] = jti,
        ["authorization"] = authHeader
    });
    RecordAudit(JsonSerializer.Serialize(safeRevokeEvent));

    ctx.Json(new
    {
        ok = revoked,
        revokedJti = jti,
        isRevoked = app.Auth.IsRevoked(jti)
    });
});

// SSRF protection check using DjongSecurity.IsSafeExternalUrl().
app.Post("/security/check-url", ctx =>
{
    var url = (ctx.Body as JsonObject)?["url"]?.GetValue<string>() ?? "";
    var safe = DjongSecurity.IsSafeExternalUrl(url);
    ctx.Json(new
    {
        ok = safe,
        url,
        safeExternalUrl = safe,
        reason = safe
            ? "Allowed public http/https destination."
            : "Blocked by SSRF guard (private, loopback, link-local, or invalid scheme)."
    }, safe ? 200 : 400);
});

// Recursive secret redaction preview using DjongSecurity.RedactSecrets().
app.Post("/security/redact", ctx =>
{
    var sample = new Dictionary<string, object?>
    {
        ["user"] = "alice",
        ["password"] = "super-secret",
        ["headers"] = new Dictionary<string, string>
        {
            ["Authorization"] = "Bearer demo-token-value",
            ["X-Api-Key"] = "sk-demo-12345",
            ["Accept"] = "application/json"
        },
        ["payload"] = ctx.Body
    };

    var redacted = DjongSecurity.RedactSecrets(sample);
    RecordAudit(JsonSerializer.Serialize(redacted));
    ctx.Json(new { ok = true, redacted });
});

// Inspect recent redacted audit log lines.
app.Get("/security/audit-logs", ctx =>
{
    var entries = auditLogs.ToArray();
    ctx.Json(new { ok = true, count = entries.Length, entries });
});

// Zero-API RPC action for SSRF URL validation (POST /__djong/rpc/security.checkUrl).
app.Action("security.checkUrl", DjongSchema.Object(new()
{
    ["url"] = DjongSchema.String().Min(1).Describe("Candidate external URL")
}).Describe("Check whether a URL passes DjongSecurity.IsSafeExternalUrl"), (input, _) =>
{
    var url = input?["url"]?.GetValue<string>() ?? "";
    return new { url, safe = DjongSecurity.IsSafeExternalUrl(url) };
});

var port = int.TryParse(Environment.GetEnvironmentVariable("PORT"), out var p) ? p : 3001;
using var server = app.Listen(port);
Console.WriteLine($"[enterprise-security] Listening on {server.Url}");
await server.WaitAsync();
