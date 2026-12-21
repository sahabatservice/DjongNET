using DjongNET;

var env = DjongEnv.Load();
var app = new DjongApp("Auth RBAC TOTP", secret: env.Get("APP_SECRET", "dev-secret-change-me"));
app.UseDefaults(csrf: true);

app.Rbac
    .Define("admin", "*")
    .Define("editor", "posts:*")
    .Define("viewer", "posts:read");

var totpSecret = DjongTotp.GenerateSecret();
Console.WriteLine($"[auth] TOTP URI: {DjongTotp.ProvisioningUri("DjongNET", "admin@example.com", totpSecret)}");

app.Post("/login", ctx =>
{
    var code = ctx.Body?["totp"]?.GetValue<string>() ?? "";
    if (!DjongTotp.Verify(totpSecret, code))
    {
        ctx.Json(new { ok = false, error = "Invalid TOTP code" }, 401);
        return;
    }
    var token = app.Auth.SignToken(new() { ["sub"] = "u1", ["role"] = "editor" }, ttlSeconds: 3600);
    ctx.Json(new { ok = true, token });
});

app.Guarded("GET", "/posts", "posts:read", ctx =>
{
    ctx.Json(new { ok = true, role = ctx.State["role"] });
    return Task.CompletedTask;
});

app.Guarded("POST", "/admin/audit", "audit:write", ctx =>
{
    ctx.Json(new { ok = true, audited = true });
    return Task.CompletedTask;
});

using var server = app.Listen(3001);
Console.WriteLine($"[auth-rbac-totp] Listening on {server.Url}");
await server.WaitAsync();
