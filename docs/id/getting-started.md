**Bahasa:** [English](../getting-started.md) | **Bahasa Indonesia**

# Memulai DjongNET

`DjongNET` adalah framework full-stack .NET 9 dengan **0 NuGet dependencies** dan fitur lengkap (*batteries-included*), terinspirasi filosofi kapal *Djong* Nusantara: mandiri, tangguh, dan dirancang bertahan puluhan tahun di atas .NET Base Class Library (BCL).

## Prasyarat

- .NET 9 SDK (`dotnet --version`)
- Tanpa paket NuGet, tanpa bundler eksternal, dan tanpa konfigurasi Kestrel yang rumit.

## Mulai Cepat

Pasang paket dari [NuGet.org](https://www.nuget.org/packages/DjongNET) atau buat kerangka aplikasi baru:

```bash
dotnet add package DjongNET
# atau buat aplikasi baru
npx create-djong net my-app
```

Buat aplikasi minimal di `Program.cs`:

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

Jalankan dengan `dotnet run`. Jika port `3000` sedang dipakai, `app.Listen(3000)` otomatis mencari port kosong berikutnya (`3001`, `3002`, ...) hingga `maxPortTries`.

## Endpoint Bawaan

| Endpoint | Metode | Deskripsi |
| --- | --- | --- |
| `/__djong/health` | `GET` | Laporan kesehatan JSON berisi uptime, jumlah route, dan daftar RPC action |
| `/__djong/rpc/<action>` | `POST` | Eksekusi Zero-API RPC dengan validasi otomatis `DjongSchema` |
| `/__djong/mcp` | `POST` | Server MCP JSON-RPC 2.0 (`tools/list`, `tools/call`) saat `EnableMcp()` aktif |
| `/__djong/llms.txt` | `GET` | Indeks teks polos daftar RPC action untuk agen AI |

## Referensi CLI

| Perintah | Deskripsi |
| --- | --- |
| `dotnet run --project src/DjongNET.Cli -- create <Name>` | Buat kerangka proyek DjongNET baru |
| `dotnet run --project src/DjongNET.Cli -- dev` | Jalankan mode pengembangan dengan `dotnet watch` |
| `dotnet run --project src/DjongNET.Cli -- start` | Jalankan dalam mode Release |
| `dotnet run --project src/DjongNET.Cli -- test` | Jalankan seluruh test suite zero-dependency |
| `dotnet run --project src/DjongNET.Cli -- build:docs` | Bangun dokumentasi dwibahasa ke `dist-site/` |
| `dotnet run --project src/DjongNET.Cli -- make:route <Name>` | Generate route mapper |
| `dotnet run --project src/DjongNET.Cli -- make:model <Name>` | Generate record model C# |
| `dotnet run --project src/DjongNET.Cli -- make:controller <Name>` | Generate controller |
| `dotnet run --project src/DjongNET.Cli -- make:middleware <Name>` | Generate middleware onion |
| `dotnet run --project src/DjongNET.Cli -- make:plugin <Name>` | Generate plugin yang bisa di-toggle |
| `dotnet run --project src/DjongNET.Cli -- make:module <Name>` | Generate modul fitur |
| `dotnet run --project src/DjongNET.Cli -- make:view <Name>` | Generate helper tampilan HTML |
| `dotnet run --project src/DjongNET.Cli -- make:test <Name>` | Generate file pengujian |
| `dotnet run --project src/DjongNET.Cli -- secret [bytes]` | Generate secret hex kriptografis |
| `dotnet run --project src/DjongNET.Cli -- doctor` | Cek runtime .NET dan kesehatan zero-dependency |
| `dotnet run --project src/DjongNET.Cli -- info` | Tampilkan versi, runtime, dan detail OS |

Selanjutnya: [Routing & RPC](./routing-and-rpc.md).

---

## Instalasi Berdasarkan Sistem Operasi

### Windows (PowerShell)
```powershell
winget install Microsoft.DotNet.SDK.9
git clone https://github.com/sahabatservice/DjongNET.git
cd DjongNET
dotnet run --project src/DjongNET.Cli -- doctor
dotnet run --project tests/DjongNET.Tests
```

### macOS (Homebrew)
```bash
brew install --cask dotnet-sdk
git clone https://github.com/sahabatservice/DjongNET.git
cd DjongNET
dotnet run --project src/DjongNET.Cli -- doctor
dotnet run --project tests/DjongNET.Tests
```

### Linux (Ubuntu / Debian)
```bash
sudo apt-get update && sudo apt-get install -y dotnet-sdk-9.0 git
git clone https://github.com/sahabatservice/DjongNET.git
cd DjongNET
dotnet run --project src/DjongNET.Cli -- doctor
dotnet run --project tests/DjongNET.Tests
```
