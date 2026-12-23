**Bahasa:** [English](./README.md) | **Bahasa Indonesia**

<div align="center">

<img src="./assets/djongnet-logo.svg" alt="Logo DjongNET" width="280" />

# DjongNET

**Framework Full-Stack .NET 9 Tanpa Dependensi Eksternal dan Batteries-Included**

[![NuGet](https://img.shields.io/nuget/v/DjongNET?style=flat-square&color=004880)](https://www.nuget.org/packages/DjongNET)
[![CI](https://img.shields.io/github/actions/workflow/status/sahabatservice/DjongNET/ci.yml?branch=main&label=CI)](https://github.com/sahabatservice/DjongNET/actions/workflows/ci.yml)
[![Docs Pages](https://img.shields.io/github/actions/workflow/status/sahabatservice/DjongNET/pages.yml?branch=main&label=Docs%20Pages)](https://github.com/sahabatservice/DjongNET/actions/workflows/pages.yml)
[![Dependencies](https://img.shields.io/badge/Dependencies-0-16a34a)](./src/DjongNET/DjongNET.csproj)
[![License](https://img.shields.io/badge/License-MIT-2563eb)](./LICENSE)
[![.NET](https://img.shields.io/badge/.NET-9.0-512bd4)](https://dotnet.microsoft.com/)

[NuGet](https://www.nuget.org/packages/DjongNET) · [Dokumentasi](https://sahabatservice.github.io/DjongNET/id/) · [Playground](https://sahabatservice.github.io/DjongLang/playground.html) · [Contoh](#mulai-cepat) · [Portal Ekosistem Djong](https://sahabatservice.github.io/)

</div>

---

## Ringkasan & Filosofi

`DjongNET` adalah framework web full-stack mandiri untuk C# dan .NET 9 yang dibangun sepenuhnya di atas .NET Base Class Library (BCL) dengan **0 dependensi NuGet**.

Terinspirasi dari kapal samudra *Djong* Nusantara yang dirancang untuk ketahanan struktural jangka panjang tanpa paku besi, `DjongNET` menghilangkan rantai dependensi pihak ketiga dan risiko supply-chain transitif. Seluruh baterai backend (`Db`, `Cache`, `Jobs`, `I18n`, `Events`, `Rbac`) diinisialisasi secara lazy saat pertama kali digunakan, menjaga waktu startup tetap cepat dan konsumsi memori terukur di Windows, macOS, dan Linux.

---

## Mulai Cepat

Pasang `DjongNET` dari [NuGet.org](https://www.nuget.org/packages/DjongNET) atau buat proyek baru dengan scaffolding:

```bash
dotnet add package DjongNET
# atau buat proyek baru
npx create-djong net my-app
```

Buat file minimal `Program.cs` menggunakan `DjongApp`, `DjongSchema`, dan endpoint MCP bawaan:

```csharp
using DjongNET;

var app = new DjongApp("Aplikasi DjongNET");
app.UseDefaults();

app.Get("/", ctx => ctx.Json(new { ok = true, message = "Selamat datang di DjongNET" }));

app.Action("greet", DjongSchema.Object(new()
{
    ["name"] = DjongSchema.String().Min(1).Describe("Nama penerima sapaan")
}).Describe("Mengembalikan pesan sapaan"), (input, _) => new
{
    greeting = $"Halo, {input!["name"]!.GetValue<string>()}!"
});

app.EnableMcp();

using var server = app.Listen(3000);
Console.WriteLine($"Berjalan di {server.Url}");
await server.WaitAsync();
```

Jalankan suite pengujian atau buat proyek baru dengan CLI bawaan:

```bash
dotnet run --project tests/DjongNET.Tests
dotnet run --project src/DjongNET.Cli -- create MyApp
dotnet run --project src/DjongNET.Cli -- doctor
```

---

## Kemampuan Bawaan

| Kategori | Kemampuan |
| --- | --- |
| **Inti & Routing** | Router segmen (`:param`, `*`), pipeline onion middleware, HTTP listener dengan auto-port fallback, dispatch in-memory `HandleAsync` untuk pengujian |
| **Zero-API RPC & Validasi** | Endpoint RPC bertipe (`/__djong/rpc/<action>`) dengan validator skema `DjongSchema` dan generator JSON Schema |
| **AI & Penemuan Agen** | Server MCP JSON-RPC 2.0 bawaan (`/__djong/mcp`), manifest aksi `/__djong/llms.txt`, probe kesehatan `/__djong/health` |
| **Keamanan Enterprise (5 Kontrol)** | 1. Proteksi URL SSRF (`DjongSecurity.IsSafeExternalUrl`) memblokir localhost, RFC1918, link-local, dan IPv4-mapped IPv6<br>2. Pencabutan token (`jti`) dan lockout brute-force login (`DjongAuth`)<br>3. Redaksi rahasia rekursif (`DjongSecurity.RedactSecrets`) untuk log dan payload<br>4. Generasi CSP nonce dan header HSTS (`djong:security`)<br>5. Webhook bertanda tangan HMAC-SHA256 dengan validasi replay-window dan proteksi SSRF (`DjongWebhooks`) |
| **Auth, Akses & Keamanan Data** | Hashing kata sandi PBKDF2-SHA256 (100.000 iterasi), token HMAC-SHA256, TOTP RFC 6238 (`DjongTotp`), RBAC wildcard (`DjongRbac`), CSRF, CORS, rate limiting, guard path-traversal statis, guard formula-injection CSV, streaming NDJSON |
| **Baterai Backend** | `DjongDB` lazy, `DjongCache` dengan TTL terbatas, antrean `DjongJobs` berprioritas dengan retry/DLQ, wildcard `DjongEvents`, `DjongI18n`, loader `.env` (`DjongEnv`), siklus hidup plugin (`Plugin`, `DisablePlugin`, `EnablePlugin`, `Unplug`) |
| **Benchmark (`ubuntu-latest`)** | **239.673 req/s** throughput dispatch in-process (murni .NET 9 BCL, 0 paket NuGet) |

---

## Instalasi (Windows / macOS / Linux)

**Paket NuGet (Direkomendasikan):**

```bash
dotnet add package DjongNET
npx create-djong net my-app
```

**Windows (PowerShell):**

```powershell
winget install Microsoft.DotNet.SDK.9
git clone https://github.com/sahabatservice/DjongNET.git
cd DjongNET
dotnet run --project src/DjongNET.Cli -- doctor
dotnet run --project tests/DjongNET.Tests
```

**macOS (Homebrew):**

```bash
brew install --cask dotnet-sdk
git clone https://github.com/sahabatservice/DjongNET.git
cd DjongNET
dotnet run --project src/DjongNET.Cli -- doctor
dotnet run --project tests/DjongNET.Tests
```

**Linux (Ubuntu / Debian):**

```bash
sudo apt-get update && sudo apt-get install -y dotnet-sdk-9.0 git
git clone https://github.com/sahabatservice/DjongNET.git
cd DjongNET
dotnet run --project src/DjongNET.Cli -- doctor
dotnet run --project tests/DjongNET.Tests
```

---

## Dokumentasi & Contoh

- **Dokumentasi Online:** [sahabatservice.github.io/DjongNET/id](https://sahabatservice.github.io/DjongNET/id/)
- **Scaffolding CLI:** `dotnet run --project src/DjongNET.Cli -- create MyApp`
- **Bab Referensi (`docs/id/`):**
  1. [Memulai](./docs/id/getting-started.md)
  2. [Routing & Zero-API RPC](./docs/id/routing-and-rpc.md)
  3. [UI, Aset Statis & Pola Offline](./docs/id/ui-and-offline.md)
  4. [Baterai Backend](./docs/id/batteries-backend.md)
  5. [Keamanan & Ketahanan 20 Tahun](./docs/id/security-and-longevity.md)
  6. [Plugin & Ekstensi](./docs/id/plugins-and-extending.md)
  7. [Referensi API](./docs/id/api-reference.md)
  8. [Deployment](./docs/id/deployment.md)
  9. [Panduan Migrasi](./docs/id/migration-guides.md)
  10. [Arsitektur](./docs/id/architecture.md)

---

## Ekosistem Djong

Jelajahi seluruh ekosistem multi-bahasa tanpa dependensi eksternal di **[Portal Ekosistem Djong](https://sahabatservice.github.io/)**:

| Proyek | Runtime | Ringkasan | Tautan |
| --- | --- | --- | --- |
| **DjongJS** | Node.js 22+ | Framework reaktif full-stack (Signals, Zero-API RPC, SQLite, MCP) | [Repo](https://github.com/sahabatservice/DjongJS) · [Docs](https://sahabatservice.github.io/DjongJS/id/) |
| **DjongPY** | Python 3.11+ | Framework full-stack dengan ASGI 3.0, SQLite, Auth, dan MCP | [Repo](https://github.com/sahabatservice/DjongPY) · [Docs](https://sahabatservice.github.io/DjongPY/id/) |
| **DjongPHP** | PHP 8.1+ | Framework tanpa Composer dengan autoloader PSR-4, SQLite, dan MCP | [Repo](https://github.com/sahabatservice/DjongPHP) · [Docs](https://sahabatservice.github.io/DjongPHP/id/) |
| **DjongNET** | .NET 9 | Framework C# tanpa NuGet di atas .NET BCL (239.673 req/s) | [Repo](https://github.com/sahabatservice/DjongNET) · [Docs](https://sahabatservice.github.io/DjongNET/id/) |
| **DjongGO** | Go 1.22+ | Framework single-binary `http.Handler` di atas stdlib Go (288.983 req/s) | [Repo](https://github.com/sahabatservice/DjongGO) · [Docs](https://sahabatservice.github.io/DjongGO/id/) |
| **DjongRS** | Rust 1.70+ | Framework Rust aman memori murni `std` tanpa crate (2.228.849 req/s) | [Repo](https://github.com/sahabatservice/DjongRS) · [Docs](https://sahabatservice.github.io/DjongRS/id/) |
| **DjongLang** | Python 3.11+ | Bahasa `.djong` immutable-by-default dengan transpiler JS/Python/C11 | [Repo](https://github.com/sahabatservice/DjongLang) · [Docs](https://sahabatservice.github.io/DjongLang/id/) |

---

## Lisensi

[MIT](./LICENSE)
