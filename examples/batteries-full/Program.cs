using System.Text.Json.Nodes;
using DjongNET;

var app = new DjongApp("Batteries Full");
app.UseDefaults();

app.I18n.Add("en", new() { ["greet"] = "Hello, {name}!" });
app.I18n.Add("id", new() { ["greet"] = "Halo, {name}!" });

app.Events.On("orders.*", (name, payload) => Console.WriteLine($"[event] {name}: {payload}"));

app.Jobs.Register("email.send", async payload =>
{
    await app.Events.EmitAsync("orders.notified", payload?["to"]?.GetValue<string>());
});

app.Post("/orders", ctx =>
{
    var row = app.Db.Insert("orders", new JsonObject
    {
        ["customer"] = ctx.Body?["customer"]?.GetValue<string>() ?? "Guest",
        ["total"] = ctx.Body?["total"]?.GetValue<double>() ?? 0
    });
    app.Cache.Set("latest_order", row["id"]!.GetValue<long>(), TimeSpan.FromMinutes(5));
    app.Jobs.Enqueue("email.send", new JsonObject { ["to"] = row["customer"]!.GetValue<string>() }, priority: 10);
    ctx.Json(new { ok = true, order = row }, 201);
});

app.Get("/orders/export.ndjson", ctx => DjongNdjson.Send(ctx, app.Db.Find("orders")));

app.Get("/greet", ctx =>
{
    var lang = ctx.Query.GetValueOrDefault("lang", "en");
    var name = ctx.Query.GetValueOrDefault("name", "Djong");
    ctx.Json(new { message = app.I18n.T("greet", lang, new() { ["name"] = name }) });
});

app.Static("/public", Path.Combine(AppContext.BaseDirectory, "public"));

await app.Jobs.RunPendingAsync();
using var server = app.Listen(3002);
Console.WriteLine($"[batteries-full] Listening on {server.Url}");
await server.WaitAsync();
