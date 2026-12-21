**Bahasa:** [English](../plugins-and-extending.md) | **Bahasa Indonesia**

# Plugin & Ekstensi

Setiap bundel middleware bawaan di DjongNET adalah sebuah plugin. Plugin dapat didaftarkan, dinonaktifkan saat runtime, diaktifkan kembali, atau dicabut sepenuhnya lengkap dengan *teardown* otomatis.

## Menulis Plugin

Sebuah plugin mendaftarkan middleware dengan label nama plugin dan secara opsional mengembalikan callback *teardown*:

```csharp
app.Plugin("custom:audit", a =>
{
    a.Use(async (ctx, next) =>
    {
        await next();
        ctx.ResHeaders["x-audited"] = "true";
    }, "custom:audit");

    return _ => Console.WriteLine("Plugin audit dilepas");
});
```

## Siklus Hidup Runtime

```csharp
app.DisablePlugin("custom:audit"); // Middleware dilewati tanpa menghapus pendaftaran
app.EnablePlugin("custom:audit");  // Mengaktifkan kembali middleware seketika
app.Unplug("custom:audit");        // Menghapus middleware dan menjalankan callback teardown
```

Mendaftarkan ulang nama plugin yang sudah ada otomatis memanggil `Unplug` pada instans sebelumnya agar tidak ada kebocoran sumber daya.

## Kustomisasi Plugin Bawaan

`app.UseDefaults()` memasang empat plugin bernama:

| Nama Plugin | Fungsi |
| --- | --- |
| `djong:security` | HSTS, `Permissions-Policy`, `COOP`, dan proteksi CSRF opsional |
| `djong:rate-limit` | Pembatasan laju per-IP berbasis jendela tetap |
| `djong:cors` | Header CORS dan penanganan preflight `OPTIONS` |
| `djong:logger` | Pencatatan durasi dan status permintaan |

Nonaktifkan atau ganti sesuai kebutuhan:

```csharp
app.UseDefaults(rateLimitMax: 200, rateLimitWindowSeconds: 60, csrf: true);
app.DisablePlugin("djong:logger");
```

## Memperluas Penyimpanan (`IDjongDb`)

Implementasikan `IDjongDb` untuk menghubungkan PostgreSQL, SQL Server, MySQL, atau SQLite sembari menjaga kode aplikasi tetap terpisah:

```csharp
public sealed class CustomSqlDb : IDjongDb
{
    // Implementasikan Insert, Get, Find, Update, Delete, Count
}

app.Db = new CustomSqlDb();
```

Selanjutnya: [Referensi API](./api-reference.md).
