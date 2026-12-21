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

Selanjutnya: [Plugin & Ekstensi](./plugins-and-extending.md).
