**Languages:** **English** | [Bahasa Indonesia](./id/plugins-and-extending.md)

# Plugins & Extending

Every built-in middleware bundle in DjongNET is itself a plugin. Plugins can be registered, disabled at runtime, re-enabled, or completely unplugged with automatic teardown.

## Writing a Plugin

A plugin registers middlewares tagged with its plugin name and optionally returns a teardown callback:

```csharp
app.Plugin("custom:audit", a =>
{
    a.Use(async (ctx, next) =>
    {
        await next();
        ctx.ResHeaders["x-audited"] = "true";
    }, "custom:audit");

    return _ => Console.WriteLine("Audit plugin torn down");
});
```

## Runtime Lifecycle

```csharp
app.DisablePlugin("custom:audit"); // Middleware is bypassed without losing registration
app.EnablePlugin("custom:audit");  // Re-activates middleware immediately
app.Unplug("custom:audit");        // Removes middlewares and invokes teardown callback
```

Re-registering an existing plugin name automatically calls `Unplug` on the previous instance first so resources are never leaked.

## Customizing Default Plugins

`app.UseDefaults()` installs four named plugins:

| Plugin Name | Purpose |
| --- | --- |
| `djong:security` | HSTS, `Permissions-Policy`, `COOP`, and optional CSRF protection |
| `djong:rate-limit` | Fixed-window per-IP rate limiting |
| `djong:cors` | CORS headers and `OPTIONS` preflight handling |
| `djong:logger` | Request timing and status logging |

Disable or replace any of them selectively:

```csharp
app.UseDefaults(rateLimitMax: 200, rateLimitWindowSeconds: 60, csrf: true);
app.DisablePlugin("djong:logger");
```

## Extending Storage (`IDjongDb`)

Implement `IDjongDb` to connect PostgreSQL, SQL Server, MySQL, or SQLite while keeping application code decoupled:

```csharp
public sealed class CustomSqlDb : IDjongDb
{
    // Implement Insert, Get, Find, Update, Delete, Count
}

app.Db = new CustomSqlDb();
```

Next: [API Reference](./api-reference.md).
