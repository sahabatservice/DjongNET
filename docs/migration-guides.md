**Languages:** **English** | [Bahasa Indonesia](./id/migration-guides.md)

# Migration Guides

Moving an existing .NET or JavaScript service to DjongNET is straightforward because every concept maps cleanly to plain C# primitives.

## From ASP.NET Core Minimal API

| ASP.NET Core | DjongNET |
| --- | --- |
| `WebApplication.CreateBuilder(args)` | `new DjongApp("My App")` |
| `app.MapGet("/users/{id}", ...)` | `app.Get("/users/:id", ctx => ...)` |
| `app.Use(async (ctx, next) => ...)` | `app.Use(async (ctx, next) => ...)` |
| `app.UseStaticFiles()` | `app.Static("/", "./public")` |
| `app.UseCors()` / `app.UseRateLimiter()` | `app.UseDefaults()` |
| `app.Run("http://localhost:3000")` | `using var s = app.Listen(3000); await s.WaitAsync();` |
| `WebApplicationFactory<Program>` tests | Direct `await app.HandleAsync("GET", "/path")` |

Because `app.HandleAsync` runs the full middleware and routing pipeline in memory, integration tests execute in milliseconds without binding sockets.

## From DjongJS to DjongNET

Teams using both DjongJS (Node.js) and DjongNET (.NET 9) share the same mental model and endpoint conventions:

| DjongJS | DjongNET |
| --- | --- |
| `new DjongApp()` | `new DjongApp()` |
| `app.useDefaults()` | `app.UseDefaults()` |
| `app.get('/path', ctx => ...)` | `app.Get("/path", ctx => ...)` |
| `app.action('name', schema, fn)` | `app.Action("name", schema, fn)` |
| `app.db` / `app.cache` / `app.jobs` / `app.i18n` / `app.events` | `app.Db` / `app.Cache` / `app.Jobs` / `app.I18n` / `app.Events` |
| `app.rbac` / `app.guarded(...)` | `app.Rbac` / `app.Guarded(...)` |
| `app.enableMcp()` | `app.EnableMcp()` |
| `app.static('/public', dir)` | `app.Static("/public", dir)` |
| `app.listen(3000)` | `app.Listen(3000)` |

The RPC wire protocol (`POST /__djong/rpc/<action>`), health check (`GET /__djong/health`), and MCP endpoints (`/__djong/mcp`, `/__djong/llms.txt`) are identical across both runtimes.

Next: [Architecture](./architecture.md).
