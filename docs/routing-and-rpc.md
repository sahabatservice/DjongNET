**Languages:** **English** | [Bahasa Indonesia](./id/routing-and-rpc.md)

# Routing & Zero-API RPC

DjongNET includes a fast segment-based router, an onion middleware pipeline, and a typed Zero-API RPC engine backed by `DjongSchema`.

## Segment Routing

Register routes with `Get`, `Post`, or the generic `Route(method, pattern, handler)` method:

```csharp
app.Get("/users/:id", ctx =>
{
    var id = ctx.Params["id"];
    var role = ctx.Query.GetValueOrDefault("role", "member");
    ctx.Json(new { id, role });
});

app.Route("GET", "/files/*", ctx =>
{
    ctx.Text($"Requested path: {ctx.Params["*"]}");
    return Task.CompletedTask;
});
```

- `:param` captures a single path segment into `ctx.Params["param"]`.
- `*` captures the remaining path segments into `ctx.Params["*"]`.
- Query string parameters are decoded into `ctx.Query`.
- Request headers are normalized to lowercase keys in `ctx.Headers`.
- JSON request bodies (`Content-Type: application/json`) are automatically parsed into `ctx.Body`.

## Onion Middleware Pipeline

Middleware executes in registration order around the terminal router:

```csharp
app.Use(async (ctx, next) =>
{
    ctx.State["requestId"] = Guid.NewGuid().ToString("N");
    await next();
    ctx.ResHeaders["x-request-id"] = (string)ctx.State["requestId"]!;
});
```

Any middleware can short-circuit a request by writing a response (`ctx.Json(...)`, `ctx.Text(...)`, or `ctx.Bytes(...)`) and returning without calling `await next()`.

## Zero-API RPC & Schema Validation

Instead of manually parsing and validating JSON payloads for every endpoint, register an RPC action with `DjongSchema`:

```csharp
var orderSchema = DjongSchema.Object(new()
{
    ["item"] = DjongSchema.String().Min(2).Max(80).Describe("Product SKU"),
    ["qty"] = DjongSchema.Number().Int().Min(1).Max(99).Describe("Quantity"),
    ["express"] = DjongSchema.Boolean().Optional().Describe("Express shipping"),
}).Describe("Create a new order");

app.Action("orders.create", orderSchema, (input, ctx) => new
{
    sku = input!["item"]!.GetValue<string>(),
    qty = input["qty"]!.GetValue<long>(),
    express = input["express"]?.GetValue<bool>() ?? false
});
```

Invoke it over HTTP:

```http
POST /__djong/rpc/orders.create
Content-Type: application/json

{"item":"DJONG-01","qty":3}
```

- Valid requests return `200 OK` with `{"ok":true,"data":{...}}`.
- Invalid requests return `400 Bad Request` with `{"ok":false,"errors":[{"path":"qty","message":"..."}]}`.
- Unknown actions return `404 Not Found`.

## Built-in MCP Server

Calling `app.EnableMcp()` exposes all registered RPC actions as Model Context Protocol (MCP) tools:

- `GET /__djong/llms.txt` lists action names and descriptions.
- `POST /__djong/mcp` handles JSON-RPC 2.0 `tools/list` (emitting JSON Schema from `DjongSchema.ToJsonSchema()`) and `tools/call` (validating `params.arguments` before executing the handler).

Next: [UI & Offline](./ui-and-offline.md).
