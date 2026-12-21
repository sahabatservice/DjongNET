**Languages:** **English** | [Bahasa Indonesia](./id/architecture.md)

# Architecture

DjongNET is organized as a small set of cohesive, zero-dependency files under `src/DjongNET/`, paired with a standalone CLI (`src/DjongNET.Cli/`) and an in-memory test runner (`tests/DjongNET.Tests/`).

## Module Map

| File | Responsibility |
| --- | --- |
| `DjongApp.cs` | Core runtime: `DjongSchema`, `DjongAuth`, `DjongContext`, segment router, onion middleware pipeline, Zero-API RPC, MCP server, CSV formula guard |
| `DjongApp.Batteries.cs` | Partial `DjongApp` wiring lazy batteries (`Db`, `Cache`, `Jobs`, `I18n`, `Events`, `Rbac`), `Guarded`, `RouteTable`, `ActionNames`, and `UseDefaults()` |
| `Batteries.cs` | `DjongCache` (TTL store) and `DjongI18n` (multi-locale translator) |
| `DjongDb.cs` | `IDjongDb` contract and thread-safe `DjongDB` JSON document store with optional file persistence |
| `DjongJobs.cs` | Priority job queue (`DjongJobs`, `DjongJob`) with retry loop and dead-letter queue |
| `DjongEvents.cs` | Wildcard event bus (`*` and `**` dot-segment matching) |
| `DjongEnv.cs` | `.env` parser and process-environment loader |
| `DjongStatic.cs` | MIME table, `DjongStatic.Resolve` traversal guard, and `app.Static(...)` |
| `DjongServer.cs` | Kestrel-free `HttpListener` server (`DjongServer`) and `app.Listen(...)` with auto-port fallback |
| `Middlewares.cs` | `DjongMiddlewares` (`Cors`, `Logger`, `CsrfProtection`, `RateLimit`) and `DjongCorsOptions` |
| `Security.cs` | `DjongRbac`, `DjongTotp` (RFC 6238 + RFC 4648 Base32), and `DjongNdjson` |

## Request Lifecycle

1. **Ingress**: `DjongServer` accepts an `HttpListenerContext` (or a test calls `app.HandleAsync(...)` directly) and constructs a `DjongContext`.
2. **Payload Guard & JSON Parse**: Bodies exceeding `_maxBodyBytes` return `413 Payload Too Large`; malformed `application/json` bodies return `400 Bad Request`.
3. **Onion Middleware Pipeline**: Active middlewares execute in registration order; disabled plugins are skipped cleanly.
4. **Terminal Dispatch**:
   - `GET /__djong/health` returns runtime diagnostics.
   - `POST /__djong/rpc/<action>` validates input via `DjongSchema` and runs the registered action.
   - Registered routes are matched segment-by-segment (`:param` and `*`).
   - Unmatched requests return `404 Not Found`; unhandled exceptions return `500 Internal Server Error`.
5. **Egress**: Outgoing headers (including automatic security headers) and `ResBody` are written back to the client.

Return to [Getting Started](./getting-started.md).
