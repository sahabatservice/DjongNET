**Bahasa:** [English](../ui-and-offline.md) | **Bahasa Indonesia**

# UI, Aset Statis & Pola Offline

DjongNET melayani aset statis, tampilan HTML, dan format data streaming langsung dari .NET BCL tanpa bundler atau reverse proxy terpisah saat pengembangan.

## Penyajian File Statis

Pasang direktori statis dengan `app.Static(urlPrefix, directory)`:

```csharp
app.Static("/assets", Path.Combine(AppContext.BaseDirectory, "public"));
```

- Permintaan ke direktori otomatis menyajikan `index.html`.
- Tipe MIME sudah dipetakan untuk `.html`, `.css`, `.js`, `.json`, `.svg`, `.png`, `.jpg`, `.webp`, `.ico`, `.woff2`, `.wasm`, dan lainnya (fallback `application/octet-stream`).
- Metode selain `GET` dan `HEAD` pada mount statis menerima `405 Method Not Allowed`.
- Upaya path traversal (`..`, `%2e%2e`, backslash, NUL byte) ditolak dengan `403 Forbidden` melalui `DjongStatic.Resolve`.

> Daftarkan `app.Static("/", ...)` setelah seluruh route API agar endpoint API tetap cocok lebih dulu sebelum fallback statis.

## Tampilan HTML Server-Rendered

Buat tampilan HTML aman XSS menggunakan `System.Net.WebUtility.HtmlEncode` dan `ctx.Bytes`:

```csharp
using System.Net;

app.Get("/hello", ctx =>
{
    var name = WebUtility.HtmlEncode(ctx.Query.GetValueOrDefault("name", "Pengunjung"));
    var html = $"<!doctype html><html><body><h1>Halo, {name}</h1></body></html>";
    ctx.Bytes(System.Text.Encoding.UTF8.GetBytes(html), "text/html; charset=utf-8");
});
```

Gunakan `dotnet run --project src/DjongNET.Cli -- make:view Dashboard` untuk membuat helper tampilan di direktori `Views/`.

## Format Data Ramah Offline

DjongNET menyediakan format data ringkas untuk sinkronisasi offline, arsip, dan cache lokal:

- **NDJSON (`DjongNdjson`)**: Ekspor baris per baris sebagai `application/x-ndjson`.
  ```csharp
  app.Get("/sync/orders.ndjson", ctx => DjongNdjson.Send(ctx, app.Db.Find("orders")));
  ```
- **CSV Aman (`DjongApp.ToCsv`)**: Ekspor laporan tabular dengan penetralan formula-injection otomatis.
- **`DjongDB` Berbasis File**: Simpan state lokal ke satu file JSON (`new DjongDB("data/app.json")` + `db.Save()`) untuk deployment desktop, edge, atau offline-first.

Selanjutnya: [Backend Batteries](./batteries-backend.md).
