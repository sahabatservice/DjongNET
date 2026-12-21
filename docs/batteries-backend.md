**Languages:** **English** | [Bahasa Indonesia](./id/batteries-backend.md)

# Batteries Backend

Every backend battery on `DjongApp` is lazily initialized on first access, keeping startup fast and memory usage minimal when a feature is unused.

## Pluggable Database (`app.Db`)

Because the .NET BCL does not include an SQLite driver, DjongNET defines the `IDjongDb` interface and ships `DjongDB`, a thread-safe in-memory JSON document store with optional file persistence:

```csharp
using System.Text.Json.Nodes;

var user = app.Db.Insert("users", new JsonObject { ["name"] = "Ayu", ["role"] = "editor" });
var found = app.Db.Get("users", user["id"]!.GetValue<long>());
var editors = app.Db.Find("users", new() { ["role"] = "editor" });
app.Db.Update("users", user["id"]!.GetValue<long>(), new JsonObject { ["role"] = "admin" });
var count = app.Db.Count("users", new() { ["role"] = "admin" });
app.Db.Delete("users", user["id"]!.GetValue<long>());
```

To persist to disk or plug in PostgreSQL, SQLite, or SQL Server, assign `app.Db`:

```csharp
var fileDb = new DjongDB("data/store.json");
app.Db = fileDb;
// Later:
fileDb.Save();
```

## TTL Cache (`app.Cache`)

Thread-safe in-memory key-value cache with per-entry expiration:

```csharp
app.Cache.Set("stats:daily", 42, TimeSpan.FromMinutes(5));
var count = app.Cache.Get<int>("stats:daily");
app.Cache.Remove("stats:daily");
```

## Background Jobs (`app.Jobs`)

In-process job queue with priority ordering (higher priority runs first, FIFO within equal priority), automatic retries, and a dead-letter queue (DLQ):

```csharp
app.Jobs.Register("email.welcome", async payload =>
{
    var to = payload?["email"]?.GetValue<string>();
    await Task.CompletedTask;
});

app.Jobs.Enqueue("email.welcome", new JsonObject { ["email"] = "ayu@example.com" }, priority: 10, maxRetries: 2);
var succeeded = await app.Jobs.RunPendingAsync();

// Inspect or requeue failed jobs from DLQ:
foreach (var dead in app.Jobs.DeadLetters)
    app.Jobs.Requeue(dead.Id);
```

## Wildcard Event Bus (`app.Events`)

Dot-separated pub/sub supporting single-segment (`*`) and multi-segment (`**`) wildcards:

```csharp
app.Events.On("orders.*", (name, payload) => Console.WriteLine($"{name}: {payload}"));
app.Events.On("audit.**", (name, payload) => Console.WriteLine($"AUDIT {name}"));

await app.Events.EmitAsync("orders.created", new { id = 1 });
app.Events.Off("orders.*");
```

## Internationalization (`app.I18n`)

Multi-locale translator with default fallback and `{var}` placeholder interpolation:

```csharp
app.I18n.Add("en", new() { ["welcome"] = "Welcome, {name}!" });
app.I18n.Add("id", new() { ["welcome"] = "Selamat datang, {name}!" });

var msg = app.I18n.T("welcome", "id", new() { ["name"] = "Budi" });
```

## Environment Loader (`DjongEnv`)

Zero-dependency `.env` parser supporting comments, `export` prefixes, quoted values, and escape expansion:

```csharp
var env = DjongEnv.Load(".env", apply: true);
var port = env.GetInt("PORT", 3000);
var debug = env.GetBool("DEBUG", false);
```

Next: [Security & 20-Year Longevity](./security-and-longevity.md).
