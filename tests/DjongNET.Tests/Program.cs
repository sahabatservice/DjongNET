using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using DjongNET;

int passed = 0, failed = 0;

async Task Test(string name, Func<Task> fn)
{
    try
    {
        await fn();
        Console.WriteLine($"  PASS  {name}");
        passed++;
    }
    catch (Exception ex)
    {
        Console.WriteLine($"  FAIL  {name}: {ex.Message}");
        failed++;
    }
}

void TestSync(string name, Action fn)
{
    try
    {
        fn();
        Console.WriteLine($"  PASS  {name}");
        passed++;
    }
    catch (Exception ex)
    {
        Console.WriteLine($"  FAIL  {name}: {ex.Message}");
        failed++;
    }
}

void AssertEq<T>(T actual, T expected, string msg = "")
{
    if (!EqualityComparer<T>.Default.Equals(actual, expected))
        throw new Exception(string.IsNullOrEmpty(msg) ? $"Expected {expected}, got {actual}" : msg);
}

Console.WriteLine("[DjongNET] Running test suite...");

await Test("routing, params, query, and auto security headers", async () =>
{
    var app = new DjongApp("Test NET");
    app.Get("/users/:id", ctx => ctx.Json(new { id = ctx.Params["id"], role = ctx.Query.GetValueOrDefault("role") }));
    var res = await app.HandleAsync("GET", "/users/42?role=admin");
    AssertEq(res.Status, 200);
    AssertEq(res.ResHeaders["x-content-type-options"], "nosniff");
    var json = JsonNode.Parse(res.ResText)!;
    AssertEq(json["id"]!.GetValue<string>(), "42");
    AssertEq(json["role"]!.GetValue<string>(), "admin");
    AssertEq(app.RouteTable.Count, 1);
});

await Test("Zero-API RPC with schema validation and health", async () =>
{
    var app = new DjongApp("RPC NET");
    app.Action("math.add", DjongSchema.Object(new()
    {
        ["a"] = DjongSchema.Number().Int(),
        ["b"] = DjongSchema.Number().Int(),
    }), (input, ctx) => new { sum = input!["a"]!.GetValue<long>() + input["b"]!.GetValue<long>() });

    AssertEq(app.ActionNames.Contains("math.add"), true);

    var ok = await app.HandleAsync("POST", "/__djong/rpc/math.add",
        new() { ["content-type"] = "application/json" },
        Encoding.UTF8.GetBytes("""{"a":7,"b":8}"""));
    AssertEq(ok.Status, 200);
    AssertEq(JsonNode.Parse(ok.ResText)!["data"]!["sum"]!.GetValue<long>(), 15L);

    var bad = await app.HandleAsync("POST", "/__djong/rpc/math.add",
        new() { ["content-type"] = "application/json" },
        Encoding.UTF8.GetBytes("""{"a":"nope","b":8}"""));
    AssertEq(bad.Status, 400);

    var health = await app.HandleAsync("GET", "/__djong/health");
    AssertEq(health.Status, 200);
});

await Test("plugins toggle, unplug teardown, and MCP", async () =>
{
    var app = new DjongApp("MCP NET", autoSecurity: false);
    int tornDown = 0;
    app.Plugin("custom:tag", a =>
    {
        a.Use(async (ctx, next) => { ctx.ResHeaders["x-tag"] = "on"; await next(); }, "custom:tag");
        return _ => tornDown++;
    });
    app.EnableMcp();
    app.Action("echo", DjongSchema.Object(new() { ["msg"] = DjongSchema.String().Min(1) }).Describe("Echo"),
        (input, _) => new { msg = input!["msg"]!.GetValue<string>() });
    app.Get("/ping", ctx => ctx.Json(new { ok = true }));

    AssertEq((await app.HandleAsync("GET", "/ping")).ResHeaders.GetValueOrDefault("x-tag"), "on");
    app.DisablePlugin("custom:tag");
    AssertEq((await app.HandleAsync("GET", "/ping")).ResHeaders.ContainsKey("x-tag"), false);
    app.EnablePlugin("custom:tag");
    AssertEq((await app.HandleAsync("GET", "/ping")).ResHeaders.GetValueOrDefault("x-tag"), "on");
    app.Unplug("custom:tag");
    AssertEq(tornDown, 1);

    var llms = await app.HandleAsync("GET", "/__djong/llms.txt");
    AssertEq(llms.Status, 200);
    AssertEq(llms.ResText.Contains("echo"), true);

    var list = await app.HandleAsync("POST", "/__djong/mcp",
        new() { ["content-type"] = "application/json" },
        Encoding.UTF8.GetBytes("""{"jsonrpc":"2.0","id":1,"method":"tools/list"}"""));
    AssertEq(list.Status, 200);

    var mcp = await app.HandleAsync("POST", "/__djong/mcp",
        new() { ["content-type"] = "application/json" },
        Encoding.UTF8.GetBytes("""{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"echo","arguments":{"msg":"hello"}}}"""));
    AssertEq(mcp.Status, 200);
    AssertEq(JsonNode.Parse(mcp.ResText)!["result"]!["structuredContent"]!["msg"]!.GetValue<string>(), "hello");
});

await Test("Auth PBKDF2, HMAC tokens, payload limit, and CSV guard", async () =>
{
    var auth = new DjongAuth("secret-key");
    var hash = auth.HashPassword("P@ss123");
    AssertEq(auth.VerifyPassword("P@ss123", hash), true);
    AssertEq(auth.VerifyPassword("wrong", hash), false);

    var token = auth.SignToken(new() { ["sub"] = "u1" }, 60);
    AssertEq(auth.VerifyToken(token)!["sub"]!.GetValue<string>(), "u1");

    var app = new DjongApp(maxBodyBytes: 32);
    var big = await app.HandleAsync("POST", "/any", null, new byte[64]);
    AssertEq(big.Status, 413);

    var csv = DjongApp.ToCsv([new() { ["cell"] = "=SUM(A1:A2)", ["ok"] = "1" }]);
    AssertEq(csv.Contains("'=SUM(A1:A2)"), true);
});

TestSync("DjongDB CRUD and file persistence via lazy app.Db", () =>
{
    var tmpFile = Path.Combine(Path.GetTempPath(), $"djongnet-db-{Guid.NewGuid():N}.json");
    try
    {
        var app = new DjongApp();
        var r1 = app.Db.Insert("items", new JsonObject { ["name"] = "Alpha", ["tag"] = "a" });
        var r2 = app.Db.Insert("items", new JsonObject { ["name"] = "Beta", ["tag"] = "b" });
        AssertEq(r1["id"]!.GetValue<long>(), 1L);
        AssertEq(app.Db.Count("items"), 2);
        AssertEq(app.Db.Find("items", new() { ["tag"] = "b" }).Count, 1);
        AssertEq(app.Db.Update("items", 1L, new JsonObject { ["name"] = "Alpha2" }), true);
        AssertEq(app.Db.Get("items", 1L)!["name"]!.GetValue<string>(), "Alpha2");
        AssertEq(app.Db.Delete("items", r2["id"]!.GetValue<long>()), true);
        AssertEq(app.Db.Count("items"), 1);

        var fileDb = new DjongDB(tmpFile);
        fileDb.Insert("notes", new JsonObject { ["title"] = "Saved" });
        fileDb.Save();

        var reloaded = new DjongDB(tmpFile);
        AssertEq(reloaded.Count("notes"), 1);
        AssertEq(reloaded.Get("notes", 1L)!["title"]!.GetValue<string>(), "Saved");
    }
    finally
    {
        if (File.Exists(tmpFile)) File.Delete(tmpFile);
    }
});

await Test("lazy app.Cache TTL and app.I18n multi-locale", async () =>
{
    var app = new DjongApp();
    app.Cache.Set("k1", "value1", TimeSpan.FromSeconds(10));
    AssertEq(app.Cache.Get<string>("k1"), "value1");
    app.Cache.Set("exp", "soon", TimeSpan.FromMilliseconds(1));
    await Task.Delay(25);
    AssertEq(app.Cache.Get<string>("exp"), null);
    AssertEq(app.Cache.Remove("k1"), true);
    app.Cache.Clear();

    app.I18n.Add("en", new() { ["hi"] = "Hello, {name}!" });
    app.I18n.Add("id", new() { ["hi"] = "Halo, {name}!" });
    AssertEq(app.I18n.T("hi", "id", new() { ["name"] = "Nusantara" }), "Halo, Nusantara!");
    AssertEq(app.I18n.T("hi", "fr", new() { ["name"] = "World" }), "Hello, World!");
});

await Test("lazy app.Jobs priority, retry, DLQ, and requeue", async () =>
{
    var app = new DjongApp();
    var order = new List<string>();
    int failCount = 0;

    app.Jobs.Register("work", p => order.Add(p!["label"]!.GetValue<string>()));
    app.Jobs.Register("flaky", _ =>
    {
        failCount++;
        if (failCount <= 2) throw new InvalidOperationException("boom");
    });

    app.Jobs.Enqueue("work", new JsonObject { ["label"] = "low" }, priority: 1);
    app.Jobs.Enqueue("work", new JsonObject { ["label"] = "high" }, priority: 10);
    var flakyId = app.Jobs.Enqueue("flaky", null, priority: 5, maxRetries: 1);

    var ok = await app.Jobs.RunPendingAsync();
    AssertEq(ok, 2);
    AssertEq(order[0], "high");
    AssertEq(order[1], "low");
    AssertEq(app.Jobs.DeadLetters.Count, 1);
    AssertEq(app.Jobs.DeadLetters[0].Id, flakyId);

    AssertEq(app.Jobs.Requeue(flakyId), true);
    var ok2 = await app.Jobs.RunPendingAsync();
    AssertEq(ok2, 1);
    AssertEq(app.Jobs.DeadLetters.Count, 0);
});

await Test("lazy app.Events wildcard subscriptions and Off", async () =>
{
    var app = new DjongApp();
    var seen = new List<string>();
    app.Events.On("orders.*", (n, _) => seen.Add($"one:{n}"));
    app.Events.On("orders.**", (n, _) => seen.Add($"any:{n}"));

    var c1 = await app.Events.EmitAsync("orders.created");
    AssertEq(c1, 2);
    var c2 = await app.Events.EmitAsync("orders.item.added");
    AssertEq(c2, 1);
    AssertEq(seen.Contains("one:orders.created"), true);
    AssertEq(seen.Contains("any:orders.item.added"), true);

    AssertEq(app.Events.Off("orders.*"), 1);
    AssertEq(app.Events.Count, 1);
});

await Test("RBAC wildcards and Guarded routes with Bearer token", async () =>
{
    var app = new DjongApp("RBAC", secret: "rbac-secret");
    app.Rbac
        .Define("admin", "*")
        .Define("editor", "posts:*")
        .Define("viewer", "posts:read");

    app.Guarded("DELETE", "/posts/:id", "posts:delete", ctx =>
    {
        ctx.Json(new { deleted = ctx.Params["id"], role = ctx.State["role"] });
        return Task.CompletedTask;
    });

    var unauth = await app.HandleAsync("DELETE", "/posts/5");
    AssertEq(unauth.Status, 401);

    var viewerToken = app.Auth.SignToken(new() { ["sub"] = "v1", ["role"] = "viewer" });
    var forbid = await app.HandleAsync("DELETE", "/posts/5", new() { ["authorization"] = $"Bearer {viewerToken}" });
    AssertEq(forbid.Status, 403);

    var editorToken = app.Auth.SignToken(new() { ["sub"] = "e1", ["role"] = "editor" });
    var ok = await app.HandleAsync("DELETE", "/posts/5", new() { ["authorization"] = $"Bearer {editorToken}" });
    AssertEq(ok.Status, 200);
    AssertEq(JsonNode.Parse(ok.ResText)!["role"]!.GetValue<string>(), "editor");
});

TestSync("TOTP RFC 6238 generation, drift verification, and Base32", () =>
{
    var raw = Encoding.ASCII.GetBytes("12345678901234567890");
    var b32 = DjongTotp.Base32Encode(raw);
    AssertEq(Encoding.ASCII.GetString(DjongTotp.Base32Decode(b32)), "12345678901234567890");
    // RFC 6238 SHA-1 test vector at T=59 (8 digits => 94287082, 6 digits => 287082)
    AssertEq(DjongTotp.CodeFromKey(raw, 59, digits: 8), "94287082");

    var secret = DjongTotp.GenerateSecret();
    var code = DjongTotp.Generate(secret, unixSeconds: 1_700_000_000);
    AssertEq(DjongTotp.Verify(secret, code, unixSeconds: 1_700_000_029, window: 1), true);
    AssertEq(DjongTotp.Verify(secret, "000000", unixSeconds: 1_700_000_000, window: 0), code == "000000");
    AssertEq(DjongTotp.ProvisioningUri("DjongNET", "u@test.local", secret).StartsWith("otpauth://totp/"), true);
});

await Test("NDJSON export, parse, and HTTP response", async () =>
{
    var text = DjongNdjson.Export([new { id = 1, name = "A" }, new { id = 2, name = "B" }]);
    var parsed = DjongNdjson.Parse(text);
    AssertEq(parsed.Count, 2);
    AssertEq(parsed[1]!["name"]!.GetValue<string>(), "B");

    var app = new DjongApp();
    app.Get("/dump", ctx => DjongNdjson.Send(ctx, [new { ok = true }]));
    var res = await app.HandleAsync("GET", "/dump");
    AssertEq(res.Status, 200);
    AssertEq(res.ResHeaders["content-type"], "application/x-ndjson; charset=utf-8");
});

TestSync("DjongEnv parsing and loading", () =>
{
    var parsed = DjongEnv.Parse("""
        # comment
        export PORT=4040 # trailing comment
        NAME="Djong\nNET"
        SINGLE='raw\nval'
        ENABLED=yes
        """);
    AssertEq(parsed.GetInt("PORT"), 4040);
    AssertEq(parsed.Get("NAME"), "Djong\nNET");
    AssertEq(parsed.Get("SINGLE"), @"raw\nval");
    AssertEq(parsed.GetBool("ENABLED"), true);

    var missing = DjongEnv.Load(Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}.env"), apply: false);
    AssertEq(missing.Values.Count, 0);
});

await Test("UseDefaults: security headers, CORS, RateLimit, Logger, and CSRF", async () =>
{
    var logs = new List<string>();
    var app = new DjongApp("Defaults");
    app.UseDefaults(rateLimitMax: 2, rateLimitWindowSeconds: 60, log: s => logs.Add(s), csrf: true);
    app.Get("/open", ctx => ctx.Json(new { ok = true }));
    app.Post("/mutate", ctx => ctx.Json(new { ok = true }));

    var preflight = await app.HandleAsync("OPTIONS", "/open", new() { ["origin"] = "https://example.com" });
    AssertEq(preflight.Status, 204);
    AssertEq(preflight.ResHeaders["access-control-allow-origin"], "*");

    var get1 = await app.HandleAsync("GET", "/open");
    AssertEq(get1.Status, 200);
    AssertEq(get1.ResHeaders.ContainsKey("strict-transport-security"), true);
    AssertEq(get1.ResHeaders.ContainsKey("set-cookie"), true);

    // Rate limit is 2 per client IP: 3rd request from same IP hits 429
    var limited = await app.HandleAsync("GET", "/open");
    AssertEq(limited.Status, 429);
    AssertEq(limited.ResHeaders.ContainsKey("retry-after"), true);

    // CSRF checks from a fresh IP
    var csrfMissing = await app.HandleAsync("POST", "/mutate", null, null, clientIp: "10.0.0.2");
    AssertEq(csrfMissing.Status, 403);

    var csrfOk = await app.HandleAsync("POST", "/mutate",
        new() { ["cookie"] = "djong_csrf=tok123", ["x-csrf-token"] = "tok123" },
        null, clientIp: "10.0.0.3");
    AssertEq(csrfOk.Status, 200);

    AssertEq(logs.Count > 0, true);
});

await Test("Static file serving and path traversal guard", async () =>
{
    var dir = Path.Combine(Path.GetTempPath(), $"djongnet-static-{Guid.NewGuid():N}");
    Directory.CreateDirectory(dir);
    try
    {
        File.WriteAllText(Path.Combine(dir, "index.html"), "<h1>Home</h1>");
        File.WriteAllText(Path.Combine(dir, "app.js"), "console.log(1);");

        var app = new DjongApp();
        app.Static("/static", dir);

        var idx = await app.HandleAsync("GET", "/static/");
        AssertEq(idx.Status, 200);
        AssertEq(idx.ResHeaders["content-type"], "text/html; charset=utf-8");

        var js = await app.HandleAsync("GET", "/static/app.js");
        AssertEq(js.Status, 200);
        AssertEq(js.ResHeaders["content-type"], "text/javascript; charset=utf-8");

        var traversal = await app.HandleAsync("GET", "/static/%2e%2e/secret.txt");
        AssertEq(traversal.Status, 403);

        var method = await app.HandleAsync("POST", "/static/app.js");
        AssertEq(method.Status, 405);
    }
    finally
    {
        Directory.Delete(dir, recursive: true);
    }
});

await Test("DjongServer Listen with auto-port fallback and live HTTP request", async () =>
{
    var app1 = new DjongApp("Server1");
    var app2 = new DjongApp("Server2");
    app2.Get("/hello", ctx => ctx.Json(new { from = "server2" }));

    using var s1 = app1.Listen(0);
    using var s2 = app2.Listen(s1.Port);
    AssertEq(s2.Port > s1.Port, true, $"Expected fallback port > {s1.Port}, got {s2.Port}");

    using var http = new HttpClient();
    var body = await http.GetStringAsync($"{s2.Url}/hello");
    AssertEq(JsonNode.Parse(body)!["from"]!.GetValue<string>(), "server2");
});

TestSync("SSRF guard (DjongSecurity.IsSafeExternalUrl)", () =>
{
    AssertEq(DjongSecurity.IsSafeExternalUrl("https://example.com/webhook"), true);
    AssertEq(DjongSecurity.IsSafeExternalUrl("http://8.8.8.8/ping"), true);
    AssertEq(DjongSecurity.IsSafeExternalUrl("https://[2606:2800:220:1:248:1893:25c8:1946]/"), true);

    string[] blocked =
    [
        "",
        "not-a-url",
        "ftp://example.com/file",
        "file:///etc/passwd",
        "http://localhost/admin",
        "https://api.localhost/v1",
        "http://printer.local/status",
        "http://0.0.0.0/",
        "http://127.0.0.1:8080/",
        "http://127.42.0.1/",
        "http://[::1]/",
        "http://10.0.0.1/",
        "http://172.16.0.1/",
        "http://172.31.255.254/",
        "http://192.168.1.1/",
        "http://169.254.169.254/latest/meta-data/",
        "http://[fc00::1]/",
        "http://[fd12:3456::1]/",
        "http://[fe80::1]/",
        "http://[::ffff:127.0.0.1]/",
        "http://[::ffff:169.254.169.254]/",
        "http://[::ffff:8.8.8.8]/"
    ];

    foreach (var url in blocked)
    {
        AssertEq(DjongSecurity.IsSafeExternalUrl(url), false, $"Expected SSRF guard to reject: {url}");
    }
});

await Test("SecureHeaders: CSP, per-request CSP nonce, and HSTS", async () =>
{
    var app = new DjongApp("CSP", autoSecurity: false);
    app.Use(DjongMiddlewares.SecureHeaders(enableCspNonce: true, hsts: true));
    app.Get("/page", ctx => ctx.Json(new { nonce = ctx.CspNonce, item = ctx.Items["csp_nonce"]?.ToString() }));

    var r1 = await app.HandleAsync("GET", "/page");
    var r2 = await app.HandleAsync("GET", "/page");
    AssertEq(r1.Status, 200);
    AssertEq(r1.ResHeaders["strict-transport-security"], "max-age=31536000; includeSubDomains");

    var j1 = JsonNode.Parse(r1.ResText)!;
    var j2 = JsonNode.Parse(r2.ResText)!;
    var n1 = j1["nonce"]!.GetValue<string>();
    var n2 = j2["nonce"]!.GetValue<string>();
    AssertEq(string.IsNullOrWhiteSpace(n1), false);
    AssertEq(j1["item"]!.GetValue<string>(), n1);
    AssertEq(n1 != n2, true, "Expected unique per-request CSP nonce");
    AssertEq(r1.ResHeaders["content-security-policy"].Contains($"'nonce-{n1}'"), true);

    var app2 = new DjongApp("CSP-Static", autoSecurity: false);
    app2.Use(DjongMiddlewares.SecureHeaders(csp: "default-src 'none'", enableCspNonce: false, hsts: false));
    app2.Get("/ok", ctx => ctx.Text("ok"));
    var r3 = await app2.HandleAsync("GET", "/ok");
    AssertEq(r3.ResHeaders["content-security-policy"], "default-src 'none'");
    AssertEq(r3.ResHeaders.ContainsKey("strict-transport-security"), false);
});

TestSync("DjongAuth token revocation (jti) and brute-force lockout", () =>
{
    var auth = new DjongAuth("auth-enterprise-secret");
    var t1 = auth.SignToken(new() { ["sub"] = "u1" }, 60);
    var claims1 = auth.VerifyToken(t1);
    AssertEq(claims1 is not null, true);
    var jti1 = claims1!["jti"]?.GetValue<string>();
    AssertEq(string.IsNullOrWhiteSpace(jti1), false);
    AssertEq(auth.IsRevoked(jti1!), false);

    AssertEq(auth.RevokeToken(t1), true);
    AssertEq(auth.IsRevoked(jti1!), true);
    AssertEq(auth.VerifyToken(t1) is null, true);

    var t2 = auth.SignToken(new() { ["sub"] = "u2" }, 60);
    var jti2 = auth.VerifyToken(t2)!["jti"]!.GetValue<string>();
    AssertEq(auth.RevokeToken(jti2), true);
    AssertEq(auth.VerifyToken(t2) is null, true);

    var key = "user@example.com";
    AssertEq(auth.IsLockedOut(key), false);
    AssertEq(auth.RecordFailedLogin(key, maxAttempts: 3, lockoutSeconds: 60), false);
    AssertEq(auth.RecordFailedLogin(key, maxAttempts: 3, lockoutSeconds: 60), false);
    AssertEq(auth.IsLockedOut(key), false);
    AssertEq(auth.RecordFailedLogin(key, maxAttempts: 3, lockoutSeconds: 60), true);
    AssertEq(auth.IsLockedOut(key), true);

    auth.ResetLoginAttempts(key);
    AssertEq(auth.IsLockedOut(key), false);
});

await Test("Secret redaction (DjongSecurity.RedactSecrets) and Logger integration", async () =>
{
    var original = new Dictionary<string, object?>
    {
        ["user"] = "alice",
        ["password"] = "hunter2",
        ["api_key"] = "ak_live_123",
        ["nested"] = new Dictionary<string, object?>
        {
            ["secret"] = "s3cr3t",
            ["token"] = "tok_999",
            ["Authorization"] = "Bearer xyz",
            ["Cookie"] = "sid=abc",
            ["Set-Cookie"] = "sid=def",
            ["apiKey"] = "k1",
            ["X-Api-Key"] = "k2",
            ["safe"] = "visible"
        }
    };

    var redacted = DjongSecurity.RedactSecrets(original);
    AssertEq(redacted["user"], "alice");
    AssertEq(redacted["password"], "[REDACTED]");
    AssertEq(redacted["api_key"], "[REDACTED]");
    AssertEq(original["password"], "hunter2", "Original dictionary should not be mutated");

    var nested = (Dictionary<string, object?>)redacted["nested"]!;
    AssertEq(nested["secret"], "[REDACTED]");
    AssertEq(nested["token"], "[REDACTED]");
    AssertEq(nested["Authorization"], "[REDACTED]");
    AssertEq(nested["Cookie"], "[REDACTED]");
    AssertEq(nested["Set-Cookie"], "[REDACTED]");
    AssertEq(nested["apiKey"], "[REDACTED]");
    AssertEq(nested["X-Api-Key"], "[REDACTED]");
    AssertEq(nested["safe"], "visible");

    var logs = new List<string>();
    var app = new DjongApp("RedactLog", autoSecurity: false);
    app.Use(DjongMiddlewares.Logger(s => logs.Add(s), includeHeaders: true));
    app.Get("/search", ctx => ctx.Json(new { ok = true }));

    await app.HandleAsync("GET", "/search?q=hello&token=supersecret", new()
    {
        ["authorization"] = "Bearer topsecret",
        ["x-api-key"] = "mykey123",
        ["user-agent"] = "DjongTest"
    });

    AssertEq(logs.Count, 1);
    AssertEq(logs[0].Contains("supersecret"), false);
    AssertEq(logs[0].Contains("topsecret"), false);
    AssertEq(logs[0].Contains("mykey123"), false);
    AssertEq(logs[0].Contains("[REDACTED]"), true);
    AssertEq(logs[0].Contains("DjongTest"), true);
});

await Test("Webhooks HMAC-SHA256 sign, verify, replay guard, and SSRF-safe SendAsync", async () =>
{
    var hooks = new DjongWebhooks("whsec_test_secret");
    var payload = """{"event":"invoice.paid","amount":100}""";
    var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    var sig = hooks.Sign(payload, now);

    AssertEq(hooks.Verify(payload, sig, now), true);
    AssertEq(hooks.Verify(payload, $"sha256={sig}", now), true);
    AssertEq(hooks.Verify(payload + "!", sig, now), false);
    AssertEq(hooks.Verify(payload, "deadbeef", now), false);
    AssertEq(hooks.Verify(payload, hooks.Sign(payload, now - 600), now - 600, maxAgeSeconds: 300), false);

    // SSRF guard blocks private URLs by default
    var blocked = false;
    try
    {
        await hooks.SendAsync("http://127.0.0.1:9999/hook", payload);
    }
    catch (InvalidOperationException)
    {
        blocked = true;
    }
    AssertEq(blocked, true, "Expected SendAsync to block loopback URL when allowPrivateUrls is false");

    // Live delivery with allowPrivateUrls: true
    string? receivedSig = null;
    long receivedTs = 0;
    string? receivedBody = null;

    var receiver = new DjongApp("WebhookReceiver", autoSecurity: false);
    receiver.Post("/hook", ctx =>
    {
        ctx.Headers.TryGetValue("x-djong-signature", out receivedSig);
        if (ctx.Headers.TryGetValue("x-djong-timestamp", out var tsStr)) long.TryParse(tsStr, out receivedTs);
        receivedBody = Encoding.UTF8.GetString(ctx.RawBody);
        ctx.Json(new { received = true });
    });

    using var server = receiver.Listen(0);
    using var http = new HttpClient();
    using var resp = await hooks.SendAsync($"{server.Url}/hook", payload, client: http, allowPrivateUrls: true);
    AssertEq((int)resp.StatusCode, 200);
    AssertEq(receivedBody, payload);
    AssertEq(receivedSig is not null && hooks.Verify(receivedBody!, receivedSig, receivedTs), true);
});

await Test("Reactive Signals micro-client endpoint (/__djong/client.js)", async () =>
{
    var app = new DjongApp("ClientJS");
    var res = await app.HandleAsync("GET", "/__djong/client.js");
    AssertEq(res.Status, 200);
    AssertEq(res.ResHeaders["content-type"], "application/javascript; charset=utf-8");
    AssertEq(res.ResText.Contains("export function signal"), true);
    AssertEq(res.ResText.Contains("export function computed"), true);
    AssertEq(res.ResText.Contains("export function effect"), true);
    AssertEq(res.ResText.Contains("export async function call"), true);
});

await Test("DjongAI zero-SDK client with SSRF guard and injectable transport", async () =>
{
    var blockedAi = new DjongAI(apiKey: "sk-test", baseUrl: "http://127.0.0.1:11434/v1");
    var blocked = false;
    try
    {
        await blockedAi.ChatAsync([new() { ["role"] = "user", ["content"] = "hi" }]);
    }
    catch (InvalidOperationException)
    {
        blocked = true;
    }
    AssertEq(blocked, true, "Expected DjongAI to block private URL by default");

    string? seenAuth = null;
    string? seenBody = null;
    var mockAi = new DjongAI(
        apiKey: "sk-mock-123",
        baseUrl: "http://127.0.0.1:11434/v1",
        defaultModel: "test-model",
        allowPrivateUrls: true,
        transport: async (req, ct) =>
        {
            seenAuth = req.Headers.Authorization?.ToString();
            seenBody = await req.Content!.ReadAsStringAsync(ct);
            var json = """{"model":"test-model","choices":[{"message":{"role":"assistant","content":"Hello from mock AI"}}]}""";
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        });

    var result = await mockAi.ChatAsync([new() { ["role"] = "user", ["content"] = "Say hello" }], temperature: 0.2);
    AssertEq(result.StatusCode, 200);
    AssertEq(result.Model, "test-model");
    AssertEq(result.Content, "Hello from mock AI");
    AssertEq(seenAuth, "Bearer sk-mock-123");
    AssertEq(seenBody is not null && seenBody.Contains("Say hello"), true);
});

await Test("LiveHub SSE pub/sub, FormatEvent, and GET /__djong/live", async () =>
{
    var frame = LiveHub.FormatEvent("ping", new { ok = true }, id: "42");
    AssertEq(frame.Contains("id: 42\n"), true);
    AssertEq(frame.Contains("event: ping\n"), true);
    AssertEq(frame.Contains("data: {\"ok\":true}\n\n"), true);

    var app = new DjongApp("LiveApp");
    var received = new List<string>();
    var unsub = app.Live.Subscribe("orders", msg => received.Add(msg));
    AssertEq(app.Live.SubscriberCount, 1);

    var delivered = app.Live.Publish("order.created", new { id = 99 }, channel: "orders");
    AssertEq(delivered, 1);
    AssertEq(received.Count, 1);
    AssertEq(received[0].Contains("event: order.created"), true);

    unsub();
    AssertEq(app.Live.SubscriberCount, 0);

    var sse = await app.HandleAsync("GET", "/__djong/live?channel=orders");
    AssertEq(sse.Status, 200);
    AssertEq(sse.ResHeaders["content-type"], "text/event-stream; charset=utf-8");
    AssertEq(sse.ResText.Contains("event: connected"), true);
    AssertEq(sse.ResText.Contains("event: order.created"), true);
});

TestSync("DjongWebSocket RFC 6455 accept key and masked/unmasked frame codec", () =>
{
    // Official RFC 6455 section 1.3 test vector
    AssertEq(DjongWebSocket.ComputeAcceptKey("dGhlIHNhbXBsZSBub25jZQ=="), "s3pPLMBiTxaQ9kYGzzhZRbK+xOo=");

    var unmaskedBytes = DjongWebSocket.EncodeFrame("Hello DjongNET");
    var unmasked = DjongWebSocket.DecodeFrame(unmaskedBytes);
    AssertEq(unmasked.Fin, true);
    AssertEq(unmasked.Opcode, (byte)0x1);
    AssertEq(unmasked.Masked, false);
    AssertEq(unmasked.Text, "Hello DjongNET");

    byte[] mask = [0x37, 0xFA, 0x21, 0x3D];
    var maskedBytes = DjongWebSocket.EncodeFrame("Secret Mask", opcode: 0x1, maskKey: mask);
    var masked = DjongWebSocket.DecodeFrame(maskedBytes);
    AssertEq(masked.Masked, true);
    AssertEq(masked.Text, "Secret Mask");

    var longText = new string('A', 300);
    var longFrame = DjongWebSocket.DecodeFrame(DjongWebSocket.EncodeFrame(longText, maskKey: mask));
    AssertEq(longFrame.Text, longText);
});

await Test("DjongTelemetry middleware and Prometheus /__djong/metrics endpoint", async () =>
{
    var app = new DjongApp("TelemetryApp", autoSecurity: false);
    app.EnableTelemetry();
    app.Get("/ok", ctx => ctx.Json(new { ok = true }));

    var okRes = await app.HandleAsync("GET", "/ok");
    AssertEq(okRes.Status, 200);
    var notFound = await app.HandleAsync("GET", "/missing");
    AssertEq(notFound.Status, 404);

    AssertEq(app.Telemetry.TotalRequests, 2L);
    AssertEq(app.Telemetry.TotalErrors, 1L);

    var metrics = await app.HandleAsync("GET", "/__djong/metrics");
    AssertEq(metrics.Status, 200);
    AssertEq(metrics.ResHeaders["content-type"], "text/plain; version=0.0.4; charset=utf-8");
    AssertEq(metrics.ResText.Contains("djong_http_requests_total{method=\"GET\",path=\"/ok\",status=\"200\"} 1"), true);
    AssertEq(metrics.ResText.Contains("djong_http_errors_total 1"), true);
    AssertEq(metrics.ResText.Contains("djong_http_request_duration_ms_sum"), true);
});

await Test("CircuitBreaker CLOSED, OPEN, HALF_OPEN state machine (sync and async)", async () =>
{
    var now = DateTimeOffset.UtcNow;
    var cb = new CircuitBreaker(failureThreshold: 2, resetTimeout: TimeSpan.FromSeconds(10), halfOpenMaxSuccesses: 1, clock: () => now);

    AssertEq(cb.State, CircuitState.CLOSED);
    AssertEq(cb.Execute(() => 42), 42);

    // 2 consecutive failures trip to OPEN
    for (int i = 0; i < 2; i++)
    {
        try { cb.Execute<int>(() => throw new InvalidOperationException("downstream error")); }
        catch (InvalidOperationException) { }
    }
    AssertEq(cb.State, CircuitState.OPEN);

    // While OPEN, calls fail fast with CircuitOpenException
    var rejected = false;
    try { await cb.ExecuteAsync(() => Task.FromResult("nope")); }
    catch (CircuitOpenException) { rejected = true; }
    AssertEq(rejected, true);

    // Advance clock past resetTimeout -> HALF_OPEN -> successful probe closes circuit
    now = now.AddSeconds(11);
    AssertEq(cb.State, CircuitState.HALF_OPEN);
    var recovered = await cb.ExecuteAsync(() => Task.FromResult("recovered"));
    AssertEq(recovered, "recovered");
    AssertEq(cb.State, CircuitState.CLOSED);
    AssertEq(cb.FailureCount, 0);
});

await Test("Visual Studio UI (GET /__djong/studio) and production 404 guard", async () =>
{
    var prevEnv = Environment.GetEnvironmentVariable("DJONG_ENV");
    try
    {
        Environment.SetEnvironmentVariable("DJONG_ENV", "development");
        var app = new DjongApp("StudioApp");
        app.Get("/items", ctx => ctx.Json(new { items = Array.Empty<int>() }));
        app.Action("items.count", DjongSchema.Object(new()).Describe("Count items"), (_, _) => 0);
        app.Plugin("custom:studio", _ => null);

        var studio = await app.HandleAsync("GET", "/__djong/studio");
        AssertEq(studio.Status, 200);
        AssertEq(studio.ResHeaders["content-type"], "text/html; charset=utf-8");
        AssertEq(studio.ResText.Contains("StudioApp Studio"), true);
        AssertEq(studio.ResText.Contains("/items"), true);
        AssertEq(studio.ResText.Contains("items.count"), true);
        AssertEq(studio.ResText.Contains("custom:studio"), true);

        Environment.SetEnvironmentVariable("DJONG_ENV", "production");
        var prod = await app.HandleAsync("GET", "/__djong/studio");
        AssertEq(prod.Status, 404);
    }
    finally
    {
        Environment.SetEnvironmentVariable("DJONG_ENV", prevEnv);
    }
});

await Test("Security hardening: 500 redaction, CRLF header guard, static traversal, bounded server body", async () =>
{
    var app = new DjongApp("HardenedApp", maxBodyBytes: 64);
    app.Get("/crash", _ => throw new InvalidOperationException("internal /etc/secret/db.conn failure"));
    app.Get("/hdr", ctx =>
    {
        ctx.SetHeader("X-Safe", "ok");
        ctx.Text("ok");
    });

    var err = await app.HandleAsync("GET", "/crash");
    AssertEq(err.Status, 500);
    AssertEq(err.ResText.Contains("/etc/secret"), false, "500 response must not leak internal exception message");
    AssertEq(err.ResText.Contains("Internal server error"), true);

    var crlfBlocked = false;
    try
    {
        var ctx = new DjongContext("GET", "/");
        ctx.SetHeader("X-Test", "ok\r\nSet-Cookie: evil=1");
    }
    catch (ArgumentException)
    {
        crlfBlocked = true;
    }
    AssertEq(crlfBlocked, true, "SetHeader must reject CRLF header injection");

    var rootDir = Path.GetTempPath();
    AssertEq(DjongStatic.Resolve(rootDir, "..\\secret.txt") is null, true);
    AssertEq(DjongStatic.Resolve(rootDir, "file\0.txt") is null, true);
    AssertEq(DjongStatic.Resolve(rootDir, "C:/Windows/win.ini") is null, true);

    var auth = new DjongAuth("secret");
    AssertEq(auth.VerifyPassword("pw", "pbkdf2$nothex$nothex"), false);
    AssertEq(auth.VerifyToken("malformed") is null, true);

    using var server = app.Listen(0);
    using var http = new HttpClient();
    using var oversizeResp = await http.PostAsync($"{server.Url}/hdr", new ByteArrayContent(new byte[128]));
    AssertEq((int)oversizeResp.StatusCode, 413);
});

Console.WriteLine($"\n[DjongNET] Passed: {passed}, Failed: {failed}");
return failed > 0 ? 1 : 0;
