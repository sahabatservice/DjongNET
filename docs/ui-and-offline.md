**Languages:** **English** | [Bahasa Indonesia](./id/ui-and-offline.md)

# UI, Static Assets & Offline Patterns

DjongNET serves static assets, HTML views, and streaming data formats directly from the .NET BCL without requiring a separate bundler or reverse proxy during development.

## Static File Serving

Mount any directory with `app.Static(urlPrefix, directory)`:

```csharp
app.Static("/assets", Path.Combine(AppContext.BaseDirectory, "public"));
```

- Directory requests automatically resolve to `index.html`.
- MIME types are mapped for `.html`, `.css`, `.js`, `.json`, `.svg`, `.png`, `.jpg`, `.webp`, `.ico`, `.woff2`, `.wasm`, and more (falling back to `application/octet-stream`).
- Non-`GET`/`HEAD` requests to a static mount receive `405 Method Not Allowed`.
- Path traversal attempts (`..`, URL-encoded `%2e%2e`, backslashes, NUL bytes) are rejected with `403 Forbidden` via `DjongStatic.Resolve`.

> Register `app.Static("/", ...)` after API routes so API endpoints match before the wildcard static fallback.

## Server-Rendered Views

Generate XSS-safe HTML views using `System.Net.WebUtility.HtmlEncode` and `ctx.Bytes` or `ctx.Text`:

```csharp
using System.Net;

app.Get("/hello", ctx =>
{
    var name = WebUtility.HtmlEncode(ctx.Query.GetValueOrDefault("name", "Visitor"));
    var html = $"<!doctype html><html><body><h1>Hello, {name}</h1></body></html>";
    ctx.Bytes(System.Text.Encoding.UTF8.GetBytes(html), "text/html; charset=utf-8");
});
```

Use `dotnet run --project src/DjongNET.Cli -- make:view Dashboard` to scaffold reusable view helpers under `Views/`.

## Offline-Friendly Data Formats

DjongNET supports lightweight, self-contained data formats for offline sync, archival, and browser caches:

- **NDJSON (`DjongNdjson`)**: Stream or dump records line-by-line as `application/x-ndjson`.
  ```csharp
  app.Get("/sync/orders.ndjson", ctx => DjongNdjson.Send(ctx, app.Db.Find("orders")));
  ```
- **Safe CSV (`DjongApp.ToCsv`)**: Export tabular reports with automatic formula-injection neutralization.
- **File-Backed `DjongDB`**: Persist local state to a single JSON file (`new DjongDB("data/app.json")` + `db.Save()`) for desktop, edge, or offline-first deployments.

Next: [Batteries Backend](./batteries-backend.md).
