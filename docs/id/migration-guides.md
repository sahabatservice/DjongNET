**Bahasa:** [English](../migration-guides.md) | **Bahasa Indonesia**

# Panduan Migrasi

Memindahkan layanan .NET atau JavaScript ke DjongNET sangat mudah karena setiap konsep dipetakan langsung ke primitif C# standar.

## Dari ASP.NET Core Minimal API

| ASP.NET Core | DjongNET |
| --- | --- |
| `WebApplication.CreateBuilder(args)` | `new DjongApp("Aplikasi Saya")` |
| `app.MapGet("/users/{id}", ...)` | `app.Get("/users/:id", ctx => ...)` |
| `app.Use(async (ctx, next) => ...)` | `app.Use(async (ctx, next) => ...)` |
| `app.UseStaticFiles()` | `app.Static("/", "./public")` |
| `app.UseCors()` / `app.UseRateLimiter()` | `app.UseDefaults()` |
| `app.Run("http://localhost:3000")` | `using var s = app.Listen(3000); await s.WaitAsync();` |
| Pengujian `WebApplicationFactory<Program>` | Langsung `await app.HandleAsync("GET", "/path")` |

Karena `app.HandleAsync` menjalankan seluruh pipeline middleware dan routing di memori, pengujian integrasi berjalan dalam milidetik tanpa membuka socket.

## Dari DjongJS ke DjongNET

Tim yang memakai DjongJS (Node.js) dan DjongNET (.NET 9) berbagi model mental dan konvensi endpoint yang sama:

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

Protokol RPC (`POST /__djong/rpc/<action>`), health check (`GET /__djong/health`), dan endpoint MCP (`/__djong/mcp`, `/__djong/llms.txt`) identik di kedua runtime.

Selanjutnya: [Arsitektur](./architecture.md).
