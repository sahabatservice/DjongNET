**Bahasa:** [English](../routing-and-rpc.md) | **Bahasa Indonesia**

# Routing & Zero-API RPC

DjongNET menyediakan router berbasis segmen yang cepat, pipeline middleware onion, dan mesin Zero-API RPC dengan validasi `DjongSchema`.

## Segment Routing

Daftarkan route menggunakan `Get`, `Post`, atau `Route(method, pattern, handler)`:

```csharp
app.Get("/users/:id", ctx =>
{
    var id = ctx.Params["id"];
    var role = ctx.Query.GetValueOrDefault("role", "member");
    ctx.Json(new { id, role });
});

app.Route("GET", "/files/*", ctx =>
{
    ctx.Text($"Path diminta: {ctx.Params["*"]}");
    return Task.CompletedTask;
});
```

- `:param` menangkap satu segmen URL ke dalam `ctx.Params["param"]`.
- `*` menangkap seluruh sisa segmen URL ke dalam `ctx.Params["*"]`.
- Parameter query otomatis di-decode ke `ctx.Query`.
- Header permintaan dinormalisasi ke huruf kecil di `ctx.Headers`.
- Body JSON (`Content-Type: application/json`) otomatis di-parse ke `ctx.Body`.

## Pipeline Middleware Onion

Middleware dijalankan sesuai urutan pendaftaran mengelilingi router utama:

```csharp
app.Use(async (ctx, next) =>
{
    ctx.State["requestId"] = Guid.NewGuid().ToString("N");
    await next();
    ctx.ResHeaders["x-request-id"] = (string)ctx.State["requestId"]!;
});
```

Middleware dapat menghentikan eksekusi lebih awal dengan mengirim respons (`ctx.Json(...)`, `ctx.Text(...)`, atau `ctx.Bytes(...)`) tanpa memanggil `await next()`.

## Zero-API RPC & Validasi Skema

Alih-alih memvalidasi JSON secara manual di tiap endpoint, daftarkan action RPC beserta `DjongSchema`:

```csharp
var orderSchema = DjongSchema.Object(new()
{
    ["item"] = DjongSchema.String().Min(2).Max(80).Describe("SKU produk"),
    ["qty"] = DjongSchema.Number().Int().Min(1).Max(99).Describe("Jumlah"),
    ["express"] = DjongSchema.Boolean().Optional().Describe("Pengiriman kilat"),
}).Describe("Buat pesanan baru");

app.Action("orders.create", orderSchema, (input, ctx) => new
{
    sku = input!["item"]!.GetValue<string>(),
    qty = input["qty"]!.GetValue<long>(),
    express = input["express"]?.GetValue<bool>() ?? false
});
```

Panggil melalui HTTP:

```http
POST /__djong/rpc/orders.create
Content-Type: application/json

{"item":"DJONG-01","qty":3}
```

- Permintaan valid mengembalikan `200 OK` dengan `{"ok":true,"data":{...}}`.
- Permintaan tidak valid mengembalikan `400 Bad Request` dengan `{"ok":false,"errors":[{"path":"qty","message":"..."}]}`.
- Action tidak dikenal mengembalikan `404 Not Found`.

## Server MCP Bawaan

Memanggil `app.EnableMcp()` mengekspos seluruh RPC action sebagai tool Model Context Protocol (MCP):

- `GET /__djong/llms.txt` menampilkan daftar nama action dan deskripsinya.
- `POST /__djong/mcp` melayani JSON-RPC 2.0 `tools/list` (mengeluarkan JSON Schema dari `DjongSchema.ToJsonSchema()`) dan `tools/call` (memvalidasi `params.arguments` sebelum menjalankan handler).

Selanjutnya: [UI & Offline](./ui-and-offline.md).
