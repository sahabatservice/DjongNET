**Bahasa:** [English](../security-and-longevity.md) | **Bahasa Indonesia**

# Keamanan & Ketahanan 20 Tahun

DjongNET dibangun di atas dua jaminan utama: keamanan berlapis (*defense-in-depth*) sejak awal dan nol risiko rantai pasok pihak ketiga.

## Mengapa Nol Dependensi NuGet

Setiap paket pihak ketiga membawa dependensi transitif, perubahan API yang merusak, dan potensi celah rantai pasok. Dengan bergantung sepenuhnya pada .NET 9 BCL (`System.Security.Cryptography`, `System.Net`, `System.Text.Json`), basis kode DjongNET tetap mudah diaudit dan dibangun untuk jangka panjang.

## Pengamanan Bawaan

Bahkan dengan `new DjongApp()`, header keamanan dasar (`X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: strict-origin-when-cross-origin`) serta batas payload 1 MB (`maxBodyBytes`) langsung aktif.

Memanggil `app.UseDefaults()` memasang empat plugin yang dapat diaktifkan atau dinonaktifkan:

- `djong:security`: Menambahkan HSTS, `Permissions-Policy`, `Cross-Origin-Opener-Policy`, dan proteksi CSRF double-submit opsional (`csrf: true`).
- `djong:rate-limit`: Pembatas laju per-IP berbasis jendela tetap yang mengirim `X-RateLimit-Limit`, `X-RateLimit-Remaining`, dan `Retry-After` saat `429 Too Many Requests`.
- `djong:cors`: Menangani header CORS dan preflight `OPTIONS` (`204 No Content`).
- `djong:logger`: Pencatatan permintaan terstruktur (`METHOD /path status ms`).

## Hash Kata Sandi & Token Tertandatangani (`app.Auth`)

```csharp
var hash = app.Auth.HashPassword("S3cur3P@ss!");
var valid = app.Auth.VerifyPassword("S3cur3P@ss!", hash);

var token = app.Auth.SignToken(new() { ["sub"] = "u1", ["role"] = "admin" }, ttlSeconds: 3600);
var claims = app.Auth.VerifyToken(token);
```

- Kata sandi memakai PBKDF2-SHA256 (100.000 iterasi) dengan salt acak 16-byte.
- Token ditandatangani dengan HMAC-SHA256 dan diverifikasi menggunakan `CryptographicOperations.FixedTimeEquals`.

## Kontrol Akses Berbasis Peran (`app.Rbac`)

Definisikan peran dengan izin spesifik, wildcard resource (`posts:*`), atau wildcard penuh (`*`), lalu lindungi route dengan `app.Guarded(...)`:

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

`Rbac.Require` memeriksa `ctx.State["role"]` lebih dulu, lalu membaca klaim `role` dari header `Authorization: Bearer <token>` yang valid. Tanpa kredensial mengembalikan `401 Unauthorized`; izin tidak cukup mengembalikan `403 Forbidden`.

## Autentikasi Dua Faktor (`DjongTotp`)

RFC 6238 TOTP dengan Base32 RFC 4648 dan verifikasi *constant-time*:

```csharp
var secret = DjongTotp.GenerateSecret();
var uri = DjongTotp.ProvisioningUri("DjongNET", "user@example.com", secret);
var code = DjongTotp.Generate(secret);
var ok = DjongTotp.Verify(secret, code, window: 1);
```

## Ekspor Data Aman

- **Pelindung Formula CSV**: `DjongApp.ToCsv(rows)` menetralkan sel yang diawali `=`, `+`, `-`, `@`, `\t`, atau `\r` dengan menambahkan tanda petik tunggal `'`.
- **NDJSON**: `DjongNdjson.Export(rows)` dan `DjongNdjson.Parse(text)` menyediakan format JSON per baris yang aman untuk streaming.

## Kontrol Keamanan Enterprise

DjongNET menyertakan lima kontrol keamanan tingkat enterprise bawaan yang dibangun sepenuhnya di atas .NET 9 BCL.

### 1. Pelindung SSRF (`DjongSecurity.IsSafeExternalUrl`)

Validasi URL eksternal sebelum mengirim permintaan HTTP dari sisi server:

```csharp
DjongSecurity.IsSafeExternalUrl("https://api.example.com/hook");    // true
DjongSecurity.IsSafeExternalUrl("http://localhost:5000/admin");     // false
DjongSecurity.IsSafeExternalUrl("http://10.0.0.5/internal");        // false (RFC1918)
DjongSecurity.IsSafeExternalUrl("http://169.254.169.254/latest/");  // false (link-local / metadata cloud)
DjongSecurity.IsSafeExternalUrl("http://[::1]/");                   // false (loopback/privat IPv6)
```

Menolak skema non-HTTP(S), `localhost`, `*.local`, `0.0.0.0`, loopback (`127.0.0.0/8`, `::1`), jaringan privat RFC1918, metadata cloud link-local (`169.254.0.0/16`), CGNAT (`100.64.0.0/10`), IPv6 unique-local (`fc00::/7`), IPv6 link-local (`fe80::/10`), serta alamat IPv4-mapped IPv6.

### 2. CSP + Nonce Per-Permintaan & HSTS (`DjongMiddlewares.SecureHeaders`)

Konfigurasikan `Content-Security-Policy` ketat dengan nonce kriptografis per permintaan (`ctx.CspNonce` / `ctx.Items["csp_nonce"]`) dan `Strict-Transport-Security` (HSTS):

```csharp
app.Use(DjongMiddlewares.SecureHeaders(csp: true, hsts: true));

app.Get("/page", ctx =>
{
    ctx.Text($"Nonce: {ctx.CspNonce}");
});
```

### 3. Pencabutan Token (`jti`) & Penguncian Login Brute-Force (`DjongAuth`)

Token dari `app.Auth.SignToken()` otomatis menyertakan klaim `jti` unik. Cabut token seketika dan kunci percobaan login gagal berulang:

```csharp
var token = app.Auth.SignToken(new() { ["sub"] = "u1" }, ttlSeconds: 3600);
app.Auth.RevokeToken(token); // VerifyToken(token) berikutnya mengembalikan null
app.Auth.IsRevoked(jti);     // true

// Penguncian brute-force (default: maxAttempts = 5, lockoutSeconds = 900)
if (app.Auth.IsLockedOut(email))
{
    ctx.Json(new { ok = false, error = "Too many failed attempts" }, 429);
    return;
}
app.Auth.RecordFailedLogin(email, maxAttempts: 5, lockoutSeconds: 900);
app.Auth.ResetLoginAttempts(email);
```

### 4. Redaksi Rahasia Otomatis (`DjongSecurity.RedactSecrets`)

Mengkloning dictionary dan struktur JSON secara rekursif sambil mengganti key sensitif (`password`, `secret`, `token`, `authorization`, `cookie`, `set-cookie`, `api_key`, `apikey`, `x-api-key`) dengan `"[REDACTED]"`:

```csharp
var safe = DjongSecurity.RedactSecrets(new Dictionary<string, object?>
{
    ["user"] = "alice",
    ["password"] = "S3cur3P@ss!",
    ["headers"] = new Dictionary<string, string> { ["Authorization"] = "Bearer tok_1" },
});
```

### 5. Webhook HMAC-SHA256 dengan Jendela Replay (`DjongWebhooks`)

Tandatangani, verifikasi secara constant-time dengan jendela replay 300 detik, dan kirim webhook dengan proteksi SSRF:

```csharp
var hooks = new DjongWebhooks("whsec_live_123");
var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
var sig = hooks.Sign(payload, ts);
var valid = hooks.Verify(payload, sig, ts, maxAgeSeconds: 300);

// Memeriksa DjongSecurity.IsSafeExternalUrl() sebelum mengirim
await hooks.SendAsync("https://partner.example.com/webhook", payload);
```

Selanjutnya: [Plugin & Ekstensi](./plugins-and-extending.md).
