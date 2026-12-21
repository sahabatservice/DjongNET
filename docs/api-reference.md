**Languages:** **English** | [Bahasa Indonesia](./id/api-reference.md)

# API Reference

Complete reference for the `DjongNET` namespace.

## `DjongApp`

| Member | Signature / Behavior |
| --- | --- |
| Constructor | `new DjongApp(string name = "DjongNET App", string? secret = null, int maxBodyBytes = 1_048_576, bool autoSecurity = true)` |
| `Auth` | `DjongAuth` instance for PBKDF2 hashing and HMAC-SHA256 tokens |
| `Db` | Lazy `IDjongDb` (defaults to `DjongDB`; settable for custom adapters) |
| `Cache` | Lazy `DjongCache` (bounded TTL in-memory store) |
| `Jobs` | Lazy `DjongJobs` (priority queue with retries and DLQ) |
| `I18n` | Lazy `DjongI18n` (multi-locale translator with `{var}` interpolation) |
| `Events` | Lazy `DjongEvents` (dot-separated wildcard event bus) |
| `Rbac` | Lazy `DjongRbac` bound to `Auth` |
| `Route` / `Get` / `Post` | Registers segment routes (`:param`, `*`) |
| `Guarded` | `Guarded(method, pattern, permission, handler)` wraps route with `Rbac.Require` |
| `Action` | Registers a Zero-API RPC handler with optional `DjongSchema` |
| `Use` | Appends an onion `DjongMiddleware` |
| `UseDefaults` | Installs `djong:security`, `djong:rate-limit`, `djong:cors`, `djong:logger` |
| `Plugin` / `DisablePlugin` / `EnablePlugin` / `Unplug` | Manages plugin lifecycle and teardown |
| `Static` | `Static(urlPrefix, directory)` serves static files with path-traversal guard |
| `EnableMcp` | Exposes `/__djong/mcp` and `/__djong/llms.txt` |
| `Listen` | `Listen(int port = 3000, string host = "localhost", int maxPortTries = 10)` returns `DjongServer` |
| `HandleAsync` | In-memory request dispatcher for direct testing without sockets |
| `RouteTable` / `ActionNames` | Read-only inspection of registered routes and RPC actions |
| `ToCsv` | Static CSV exporter with formula-injection neutralization |

## `DjongContext`

- Request properties: `Method`, `RawPath`, `Path`, `Query`, `Headers`, `Params`, `RawBody`, `Body`, `ClientIp`, `State`.
- Response properties/methods: `Status`, `ResHeaders`, `ResBody`, `ResText`, `Sent`, `Json(data, status)`, `Text(content, status)`, `Bytes(data, contentType, status)`.

## `DjongSchema`

- Builders: `String()`, `Number()`, `Boolean()`, `Object(Dictionary<string, DjongSchema>)`.
- Modifiers: `Optional()`, `Describe(text)`, `Min(n)`, `Max(n)`, `Int()`.
- Methods: `Parse(JsonNode? node, string path = "root")`, `ToJsonSchema()`.

## Middlewares & Security Utilities

- `DjongMiddlewares`: `Cors(DjongCorsOptions?)`, `Logger(Action<string>?)`, `CsrfProtection()`, `RateLimit(max, windowSeconds, clock?)`.
- `DjongTotp`: `GenerateSecret(bytes)`, `Base32Encode`, `Base32Decode`, `CodeFromKey`, `Generate`, `Verify`, `ProvisioningUri`.
- `DjongNdjson`: `Export(rows)`, `Parse(text)`, `Send(ctx, rows)`.
- `DjongEnv`: `Parse(text)`, `Load(path, apply)`, `Get`, `GetInt`, `GetBool`, `Values`.
- `DjongStatic`: `ContentType(file)`, `Resolve(root, relative)`.

Next: [Deployment](./deployment.md).
