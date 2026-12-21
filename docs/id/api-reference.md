**Bahasa:** [English](../api-reference.md) | **Bahasa Indonesia**

# Referensi API

Referensi lengkap untuk namespace `DjongNET`.

## `DjongApp`

| Anggota | Tanda Tangan / Perilaku |
| --- | --- |
| Konstruktor | `new DjongApp(string name = "DjongNET App", string? secret = null, int maxBodyBytes = 1_048_576, bool autoSecurity = true)` |
| `Auth` | Instans `DjongAuth` untuk hashing PBKDF2 dan token HMAC-SHA256 |
| `Db` | `IDjongDb` lazy (default `DjongDB`; dapat diganti dengan adapter kustom) |
| `Cache` | `DjongCache` lazy (penyimpanan in-memory berbasis TTL) |
| `Jobs` | `DjongJobs` lazy (antrean prioritas dengan retry dan DLQ) |
| `I18n` | `DjongI18n` lazy (penerjemah multi-locale dengan interpolasi `{var}`) |
| `Events` | `DjongEvents` lazy (event bus wildcard berbasis segmen titik) |
| `Rbac` | `DjongRbac` lazy terhubung dengan `Auth` |
| `Route` / `Get` / `Post` | Mendaftarkan route segmen (`:param`, `*`) |
| `Guarded` | `Guarded(method, pattern, permission, handler)` melindungi route dengan `Rbac.Require` |
| `Action` | Mendaftarkan handler Zero-API RPC dengan `DjongSchema` opsional |
| `Use` | Menambahkan `DjongMiddleware` ke pipeline onion |
| `UseDefaults` | Memasang `djong:security`, `djong:rate-limit`, `djong:cors`, `djong:logger` |
| `Plugin` / `DisablePlugin` / `EnablePlugin` / `Unplug` | Mengelola siklus hidup plugin dan teardown |
| `Static` | `Static(urlPrefix, directory)` menyajikan file statis dengan pelindung path traversal |
| `EnableMcp` | Mengekspos `/__djong/mcp` dan `/__djong/llms.txt` |
| `Listen` | `Listen(int port = 3000, string host = "localhost", int maxPortTries = 10)` mengembalikan `DjongServer` |
| `HandleAsync` | Dispatcher in-memory untuk pengujian langsung tanpa socket |
| `RouteTable` / `ActionNames` | Daftar read-only route dan action RPC yang terdaftar |
| `ToCsv` | Eksportir CSV statis dengan penetralan formula-injection |

## `DjongContext`

- Properti permintaan: `Method`, `RawPath`, `Path`, `Query`, `Headers`, `Params`, `RawBody`, `Body`, `ClientIp`, `State`.
- Properti/metode respons: `Status`, `ResHeaders`, `ResBody`, `ResText`, `Sent`, `Json(data, status)`, `Text(content, status)`, `Bytes(data, contentType, status)`.

## `DjongSchema`

- Pembuat skema: `String()`, `Number()`, `Boolean()`, `Object(Dictionary<string, DjongSchema>)`.
- Pengubah: `Optional()`, `Describe(text)`, `Min(n)`, `Max(n)`, `Int()`.
- Metode: `Parse(JsonNode? node, string path = "root")`, `ToJsonSchema()`.

## Middleware & Utilitas Keamanan

- `DjongMiddlewares`: `Cors(DjongCorsOptions?)`, `Logger(Action<string>?)`, `CsrfProtection()`, `RateLimit(max, windowSeconds, clock?)`.
- `DjongTotp`: `GenerateSecret(bytes)`, `Base32Encode`, `Base32Decode`, `CodeFromKey`, `Generate`, `Verify`, `ProvisioningUri`.
- `DjongNdjson`: `Export(rows)`, `Parse(text)`, `Send(ctx, rows)`.
- `DjongEnv`: `Parse(text)`, `Load(path, apply)`, `Get`, `GetInt`, `GetBool`, `Values`.
- `DjongStatic`: `ContentType(file)`, `Resolve(root, relative)`.

Selanjutnya: [Deployment](./deployment.md).
