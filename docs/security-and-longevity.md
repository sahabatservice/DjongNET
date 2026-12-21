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

Next: [Plugins & Extending](./plugins-and-extending.md).
