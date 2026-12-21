**Bahasa:** [English](../architecture.md) | **Bahasa Indonesia**

# Arsitektur

DjongNET disusun sebagai sekumpulan file ringkas tanpa dependensi di bawah `src/DjongNET/`, dipadukan dengan CLI mandiri (`src/DjongNET.Cli/`) dan runner pengujian in-memory (`tests/DjongNET.Tests/`).

## Peta Modul

| File | Tanggung Jawab |
| --- | --- |
| `DjongApp.cs` | Runtime inti: `DjongSchema`, `DjongAuth`, `DjongContext`, segment router, pipeline middleware onion, Zero-API RPC, server MCP, pelindung formula CSV |
| `DjongApp.Batteries.cs` | Partial `DjongApp` yang menyediakan properti lazy (`Db`, `Cache`, `Jobs`, `I18n`, `Events`, `Rbac`), `Guarded`, `RouteTable`, `ActionNames`, dan `UseDefaults()` |
| `Batteries.cs` | `DjongCache` (cache TTL) dan `DjongI18n` (penerjemah multi-locale) |
| `DjongDb.cs` | Kontrak `IDjongDb` dan `DjongDB` (penyimpanan dokumen JSON thread-safe dengan persistensi file opsional) |
| `DjongJobs.cs` | Antrean job prioritas (`DjongJobs`, `DjongJob`) dengan mekanisme retry dan dead-letter queue |
| `DjongEvents.cs` | Event bus wildcard (`*` dan `**` berbasis segmen titik) |
| `DjongEnv.cs` | Parser `.env` dan loader variabel lingkungan proses |
| `DjongStatic.cs` | Tabel MIME, pelindung traversal `DjongStatic.Resolve`, dan `app.Static(...)` |
| `DjongServer.cs` | Server `HttpListener` tanpa Kestrel (`DjongServer`) dan `app.Listen(...)` dengan fallback port otomatis |
| `Middlewares.cs` | `DjongMiddlewares` (`Cors`, `Logger`, `CsrfProtection`, `RateLimit`) dan `DjongCorsOptions` |
| `Security.cs` | `DjongRbac`, `DjongTotp` (RFC 6238 + RFC 4648 Base32), dan `DjongNdjson` |

## Siklus Hidup Permintaan

1. **Ingress**: `DjongServer` menerima `HttpListenerContext` (atau pengujian memanggil `app.HandleAsync(...)` langsung) dan membentuk `DjongContext`.
2. **Batas Payload & Parse JSON**: Body melebihi `_maxBodyBytes` mengembalikan `413 Payload Too Large`; JSON tidak valid pada `application/json` mengembalikan `400 Bad Request`.
3. **Pipeline Middleware Onion**: Middleware aktif berjalan sesuai urutan pendaftaran; plugin nonaktif dilewati.
4. **Dispatch Terminal**:
   - `GET /__djong/health` mengembalikan diagnostik runtime.
   - `POST /__djong/rpc/<action>` memvalidasi input memakai `DjongSchema` dan menjalankan action terdaftar.
   - Route terdaftar dicocokkan per segmen (`:param` dan `*`).
   - Permintaan tak cocok mengembalikan `404 Not Found`; pengecualian tak tertangani mengembalikan `500 Internal Server Error`.
5. **Egress**: Header respons (termasuk header keamanan otomatis) dan `ResBody` dikirim kembali ke klien.

Kembali ke [Memulai](./getting-started.md).
