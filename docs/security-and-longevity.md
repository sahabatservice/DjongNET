**Languages:** **English** | [Bahasa Indonesia](./id/security-and-longevity.md)

# Security & 20-Year Longevity

DjongNET is designed around two core guarantees: defense-in-depth security out of the box, and zero third-party supply chain risk.

## Why Zero NuGet Dependencies

Every third-party package introduces transitive dependencies, breaking upgrades, and supply-chain exposure. By relying exclusively on the .NET 9 BCL (`System.Security.Cryptography`, `System.Net`, `System.Text.Json`), a DjongNET codebase remains auditable and buildable across long enterprise lifecycles.

## Default Security Hardening

Even with `new DjongApp()`, basic security headers (`X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: strict-origin-when-cross-origin`) and a 1 MB request payload limit (`maxBodyBytes`) are active automatically.

Calling `app.UseDefaults()` installs four toggleable plugins:

- `djong:security`: Adds HSTS, `Permissions-Policy`, `Cross-Origin-Opener-Policy`, and optional double-submit CSRF protection (`csrf: true`).
- `djong:rate-limit`: Fixed-window per-IP rate limiter emitting `X-RateLimit-Limit`, `X-RateLimit-Remaining`, and `Retry-After` on `429 Too Many Requests`.
- `djong:cors`: Handles CORS headers and `OPTIONS` preflight (`204 No Content`).
- `djong:logger`: Structured request logging (`METHOD /path status ms`).

## Password Hashing & Signed Tokens (`app.Auth`)

```csharp
var hash = app.Auth.HashPassword("S3cur3P@ss!");
var valid = app.Auth.VerifyPassword("S3cur3P@ss!", hash);

var token = app.Auth.SignToken(new() { ["sub"] = "u1", ["role"] = "admin" }, ttlSeconds: 3600);
var claims = app.Auth.VerifyToken(token);
```

- Passwords use PBKDF2-SHA256 with 100,000 iterations and a 16-byte random salt.
- Tokens are signed with HMAC-SHA256 and verified using `CryptographicOperations.FixedTimeEquals`.

## Role-Based Access Control (`app.Rbac`)

Define roles with exact permissions, resource wildcards (`posts:*`), or superuser wildcard (`*`), then protect routes with `app.Guarded(...)`:

```csharp
app.Rbac
    .Define("admin", "*")
    .Define("editor", "posts:*")
    .Define("viewer", "posts:read");

app.Guarded("DELETE", "/posts/:id", "posts:delete", ctx =>
{
    ctx.Json(new { deleted = ctx.Params["id"] });
    return Task.CompletedTask;
});
```

`Rbac.Require` checks `ctx.State["role"]` first, then falls back to the `role` claim inside a valid `Authorization: Bearer <token>` header. Missing credentials receive `401 Unauthorized`; insufficient permissions receive `403 Forbidden`.

## Two-Factor Authentication (`DjongTotp`)

RFC 6238 TOTP with RFC 4648 Base32 encoding and constant-time verification:

```csharp
var secret = DjongTotp.GenerateSecret();
var uri = DjongTotp.ProvisioningUri("DjongNET", "user@example.com", secret);
var code = DjongTotp.Generate(secret);
var ok = DjongTotp.Verify(secret, code, window: 1);
```

## Safe Data Exports

- **CSV Formula Guard**: `DjongApp.ToCsv(rows)` neutralizes cells starting with `=`, `+`, `-`, `@`, `\t`, or `\r` by prefixing a single quote `'`.
- **NDJSON**: `DjongNdjson.Export(rows)` and `DjongNdjson.Parse(text)` provide safe, streaming-friendly newline-delimited JSON.

## Enterprise Security Controls

DjongNET ships five built-in enterprise security controls powered exclusively by the .NET 9 BCL.

### 1. SSRF Guard (`DjongSecurity.IsSafeExternalUrl`)

Validate external URLs before issuing server-side HTTP requests:

```csharp
DjongSecurity.IsSafeExternalUrl("https://api.example.com/hook");    // true
DjongSecurity.IsSafeExternalUrl("http://localhost:5000/admin");     // false
DjongSecurity.IsSafeExternalUrl("http://10.0.0.5/internal");        // false (RFC1918)
DjongSecurity.IsSafeExternalUrl("http://169.254.169.254/latest/");  // false (link-local / cloud metadata)
DjongSecurity.IsSafeExternalUrl("http://[::1]/");                   // false (IPv6 loopback/private)
```

Rejects non-HTTP(S) schemes, `localhost`, `*.local`, `0.0.0.0`, loopback (`127.0.0.0/8`, `::1`), RFC1918 private networks, link-local cloud metadata (`169.254.0.0/16`), CGNAT (`100.64.0.0/10`), IPv6 unique-local (`fc00::/7`), IPv6 link-local (`fe80::/10`), and IPv4-mapped IPv6 addresses.

### 2. CSP + Per-Request Nonce & HSTS (`DjongMiddlewares.SecureHeaders`)

Configure strict `Content-Security-Policy` with a per-request cryptographic nonce (`ctx.CspNonce` / `ctx.Items["csp_nonce"]`) and `Strict-Transport-Security` (HSTS):

```csharp
app.Use(DjongMiddlewares.SecureHeaders(csp: true, hsts: true));

app.Get("/page", ctx =>
{
    ctx.Text($"Nonce: {ctx.CspNonce}");
});
```

### 3. Token Revocation (`jti`) & Brute-Force Login Lockout (`DjongAuth`)

Tokens signed by `app.Auth.SignToken()` automatically include a unique `jti` claim. Revoke tokens immediately and lock out repeated failed logins:

```csharp
var token = app.Auth.SignToken(new() { ["sub"] = "u1" }, ttlSeconds: 3600);
app.Auth.RevokeToken(token); // subsequent VerifyToken(token) returns null
app.Auth.IsRevoked(jti);     // true

// Brute-force lockout (default: maxAttempts = 5, lockoutSeconds = 900)
if (app.Auth.IsLockedOut(email))
{
    ctx.Json(new { ok = false, error = "Too many failed attempts" }, 429);
    return;
}
app.Auth.RecordFailedLogin(email, maxAttempts: 5, lockoutSeconds: 900);
app.Auth.ResetLoginAttempts(email);
```

### 4. Automatic Secret Redaction (`DjongSecurity.RedactSecrets`)

Recursively clones dictionaries and JSON structures while replacing sensitive keys (`password`, `secret`, `token`, `authorization`, `cookie`, `set-cookie`, `api_key`, `apikey`, `x-api-key`) with `"[REDACTED]"`:

```csharp
var safe = DjongSecurity.RedactSecrets(new Dictionary<string, object?>
{
    ["user"] = "alice",
    ["password"] = "S3cur3P@ss!",
    ["headers"] = new Dictionary<string, string> { ["Authorization"] = "Bearer tok_1" },
});
```

### 5. Webhooks HMAC-SHA256 with Replay Window (`DjongWebhooks`)

Sign, verify in constant time with a 300-second replay window, and deliver SSRF-protected webhooks:

```csharp
var hooks = new DjongWebhooks("whsec_live_123");
var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
var sig = hooks.Sign(payload, ts);
var valid = hooks.Verify(payload, sig, ts, maxAgeSeconds: 300);

// Enforces DjongSecurity.IsSafeExternalUrl() before sending
await hooks.SendAsync("https://partner.example.com/webhook", payload);
```

Next: [Plugins & Extending](./plugins-and-extending.md).
