**Bahasa:** [English](../batteries-backend.md) | **Bahasa Indonesia**

# Backend Batteries

Setiap fitur backend pada `DjongApp` diinisialisasi secara *lazy* saat pertama kali diakses, sehingga startup tetap cepat dan penggunaan memori minimal ketika fitur tidak dipakai.

## Database Pluggable (`app.Db`)

Karena .NET BCL tidak menyertakan driver SQLite bawaan, DjongNET menyediakan kontrak `IDjongDb` dan implementasi `DjongDB` (penyimpanan dokumen JSON thread-safe di memori dengan persistensi file opsional):

```csharp
using System.Text.Json.Nodes;

var user = app.Db.Insert("users", new JsonObject { ["name"] = "Ayu", ["role"] = "editor" });
var found = app.Db.Get("users", user["id"]!.GetValue<long>());
var editors = app.Db.Find("users", new() { ["role"] = "editor" });
app.Db.Update("users", user["id"]!.GetValue<long>(), new JsonObject { ["role"] = "admin" });
var count = app.Db.Count("users", new() { ["role"] = "admin" });
app.Db.Delete("users", user["id"]!.GetValue<long>());
```

Untuk menyimpan ke disk atau memakai PostgreSQL, SQLite, atau SQL Server, cukup tetapkan `app.Db`:

```csharp
var fileDb = new DjongDB("data/store.json");
app.Db = fileDb;
// Simpan perubahan ke disk:
fileDb.Save();
```

## Cache TTL (`app.Cache`)

Cache key-value thread-safe dengan masa berlaku per entri:

```csharp
app.Cache.Set("stats:daily", 42, TimeSpan.FromMinutes(5));
var count = app.Cache.Get<int>("stats:daily");
app.Cache.Remove("stats:daily");
```

## Antrean Job Latar Belakang (`app.Jobs`)

Antrean job in-process dengan prioritas (angka lebih besar berjalan lebih dulu, FIFO untuk prioritas sama), retry otomatis, dan dead-letter queue (DLQ):

```csharp
app.Jobs.Register("email.welcome", async payload =>
{
    var to = payload?["email"]?.GetValue<string>();
    await Task.CompletedTask;
});

app.Jobs.Enqueue("email.welcome", new JsonObject { ["email"] = "ayu@example.com" }, priority: 10, maxRetries: 2);
var succeeded = await app.Jobs.RunPendingAsync();

// Periksa atau antre ulang job gagal dari DLQ:
foreach (var dead in app.Jobs.DeadLetters)
    app.Jobs.Requeue(dead.Id);
```

## Event Bus Wildcard (`app.Events`)

Pub/sub berbasis segmen titik dengan dukungan wildcard satu segmen (`*`) dan multi-segmen (`**`):

```csharp
app.Events.On("orders.*", (name, payload) => Console.WriteLine($"{name}: {payload}"));
app.Events.On("audit.**", (name, payload) => Console.WriteLine($"AUDIT {name}"));

await app.Events.EmitAsync("orders.created", new { id = 1 });
app.Events.Off("orders.*");
```

## Internasionalisasi (`app.I18n`)

Penerjemah multi-bahasa dengan fallback locale default dan interpolasi `{var}`:

```csharp
app.I18n.Add("en", new() { ["welcome"] = "Welcome, {name}!" });
app.I18n.Add("id", new() { ["welcome"] = "Selamat datang, {name}!" });

var msg = app.I18n.T("welcome", "id", new() { ["name"] = "Budi" });
```

## Loader Lingkungan (`DjongEnv`)

Parser `.env` tanpa dependensi yang mendukung komentar, prefiks `export`, nilai bertanda kutip, dan ekspansi escape:

```csharp
var env = DjongEnv.Load(".env", apply: true);
var port = env.GetInt("PORT", 3000);
var debug = env.GetBool("DEBUG", false);
```

## Baterai Lanjutan

### SSE Realtime (`LiveHub` + `/__djong/live`)

Hub pub/sub Server-Sent Events yang thread-safe dengan riwayat replay terbatas dan pemformatan frame SSE, tersedia melalui `GET /__djong/live`:

```csharp
var hub = new LiveHub(maxHistory: 50);
var frame = LiveHub.FormatEvent("orders.created", new { id = 101 }, id: "1");
```

### WebSocket Native RFC 6455 (`DjongWebSocket`)

Perhitungan handshake RFC 6455 dan encoder/decoder frame (`DjongWebSocketFrame`) tanpa dependensi eksternal:

```csharp
var accept = DjongWebSocket.ComputeAcceptKey(clientKey);
byte[] frame = DjongWebSocket.EncodeFrame("hello", opcode: 0x1);
```

### Klien AI Zero-SDK (`DjongAI`)

Klien chat completions OpenAI-compatible berbasis `HttpClient` dengan proteksi SSRF aktif secara default (`allowPrivateUrls: false`):

```csharp
var ai = new DjongAI(apiKey: env.Get("OPENAI_API_KEY"), defaultModel: "gpt-4o-mini");
```

### Telemetri & Prometheus (`DjongTelemetry` + `/__djong/metrics`)

Kumpulkan jumlah permintaan per route, total error, dan latensi via `DjongTelemetry.Middleware()` serta sajikan format teks Prometheus di `GET /__djong/metrics`:

```csharp
var telemetry = new DjongTelemetry();
app.Use(telemetry.Middleware());
```

### Circuit Breaker (`CircuitBreaker`)

Lindungi ketergantungan eksternal dengan state machine `CircuitState` (`CLOSED` / `OPEN` / `HALF_OPEN`), melempar `CircuitOpenException` secara cepat saat sirkuit terbuka:

```csharp
var breaker = new CircuitBreaker(failureThreshold: 5, resetTimeout: TimeSpan.FromSeconds(30), halfOpenMaxSuccesses: 1);
```

### Visual Studio UI (`/__djong/studio`)

Pantau route, RPC actions, plugin, dan status kesehatan runtime langsung di browser pada `GET /__djong/studio`.

Selanjutnya: [Keamanan & 20 Tahun](./security-and-longevity.md).
