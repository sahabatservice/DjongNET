using DjongNET;

var app = new DjongApp("Hello RPC");
app.UseDefaults();

app.Get("/", ctx => ctx.Json(new { message = "Welcome to DjongNET", health = "/__djong/health" }));
app.Get("/users/:id", ctx => ctx.Json(new { id = ctx.Params["id"], tab = ctx.Query.GetValueOrDefault("tab", "profile") }));

app.Action("math.add", DjongSchema.Object(new()
{
    ["a"] = DjongSchema.Number().Int().Describe("First integer"),
    ["b"] = DjongSchema.Number().Int().Describe("Second integer"),
}).Describe("Add two integers"), (input, _) => new
{
    sum = input!["a"]!.GetValue<long>() + input["b"]!.GetValue<long>()
});

app.EnableMcp();

using var server = app.Listen(3000);
Console.WriteLine($"[hello-rpc] Listening on {server.Url}");
await server.WaitAsync();
