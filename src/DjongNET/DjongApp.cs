using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Web;

namespace DjongNET;

/// <summary>Validation error thrown when input does not satisfy a DjongNET schema.</summary>
public sealed class SchemaException : Exception
{
    public List<Dictionary<string, string>> Errors { get; }

    /// <summary>Initializes a new <see cref="SchemaException"/> with the collected validation errors.</summary>
    public SchemaException(List<Dictionary<string, string>> errors) : base("Validation failed")
    {
        Errors = errors;
    }
}

/// <summary>Zero-dependency fluent JSON schema validator.</summary>
public sealed class DjongSchema
{
    public string Kind { get; }
    public string Description { get; private set; } = "";
    private bool _optional;
    private double? _min;
    private double? _max;
    private bool _intOnly;
    private readonly Dictionary<string, DjongSchema> _shape = new();

    /// <summary>Creates a schema node of the specified primitive or object <paramref name="kind"/>.</summary>
    private DjongSchema(string kind) => Kind = kind;

    /// <summary>Creates a string validation schema.</summary>
    public static DjongSchema String() => new("string");

    /// <summary>Creates a numeric validation schema.</summary>
    public static DjongSchema Number() => new("number");

    /// <summary>Creates a boolean validation schema.</summary>
    public static DjongSchema Boolean() => new("boolean");

    /// <summary>Creates an object validation schema with the specified field definitions.</summary>
    public static DjongSchema Object(Dictionary<string, DjongSchema> shape)
    {
        var s = new DjongSchema("object");
        foreach (var kv in shape) s._shape[kv.Key] = kv.Value;
        return s;
    }

    /// <summary>Marks this schema field as optional so <see langword="null"/> or missing values are accepted.</summary>
    public DjongSchema Optional() { _optional = true; return this; }

    /// <summary>Attaches a human-readable description used in JSON Schema and MCP metadata.</summary>
    public DjongSchema Describe(string text) { Description = text; return this; }

    /// <summary>Sets the minimum string length or numeric value constraint.</summary>
    public DjongSchema Min(double n) { _min = n; return this; }

    /// <summary>Sets the maximum string length or numeric value constraint.</summary>
    public DjongSchema Max(double n) { _max = n; return this; }

    /// <summary>Restricts a numeric schema to whole integer values.</summary>
    public DjongSchema Int() { _intOnly = true; return this; }

    /// <summary>Validates <paramref name="node"/> against this schema and returns the parsed value, or throws <see cref="SchemaException"/>.</summary>
    public JsonNode? Parse(JsonNode? node, string path = "root")
    {
        if (node is null)
        {
            if (_optional) return null;
            throw new SchemaException([new() { ["path"] = path, ["message"] = "Field is required" }]);
        }

        switch (Kind)
        {
            case "string":
                if (node is not JsonValue sv || !sv.TryGetValue<string>(out var str))
                    throw new SchemaException([new() { ["path"] = path, ["message"] = "Expected string" }]);
                if (_min.HasValue && str.Length < _min.Value)
                    throw new SchemaException([new() { ["path"] = path, ["message"] = $"Minimum length is {_min}" }]);
                if (_max.HasValue && str.Length > _max.Value)
                    throw new SchemaException([new() { ["path"] = path, ["message"] = $"Maximum length is {_max}" }]);
                return JsonValue.Create(str);

            case "number":
                if (node is not JsonValue nv || !nv.TryGetValue<double>(out var num))
                    throw new SchemaException([new() { ["path"] = path, ["message"] = "Expected number" }]);
                if (_intOnly && Math.Abs(num % 1) > double.Epsilon)
                    throw new SchemaException([new() { ["path"] = path, ["message"] = "Expected integer" }]);
                if (_min.HasValue && num < _min.Value)
                    throw new SchemaException([new() { ["path"] = path, ["message"] = $"Minimum value is {_min}" }]);
                if (_max.HasValue && num > _max.Value)
                    throw new SchemaException([new() { ["path"] = path, ["message"] = $"Maximum value is {_max}" }]);
                return _intOnly ? JsonValue.Create((long)num) : JsonValue.Create(num);

            case "boolean":
                if (node is not JsonValue bv || !bv.TryGetValue<bool>(out var b))
                    throw new SchemaException([new() { ["path"] = path, ["message"] = "Expected boolean" }]);
                return JsonValue.Create(b);

            case "object":
                if (node is not JsonObject obj)
                    throw new SchemaException([new() { ["path"] = path, ["message"] = "Expected object" }]);
                var result = new JsonObject();
                var errs = new List<Dictionary<string, string>>();
                foreach (var (key, schema) in _shape)
                {
                    var fieldPath = path == "root" ? key : $"{path}.{key}";
                    try
                    {
                        var parsed = schema.Parse(obj[key], fieldPath);
                        if (parsed is not null) result[key] = parsed.DeepClone();
                    }
                    catch (SchemaException ex)
                    {
                        errs.AddRange(ex.Errors);
                    }
                }
                if (errs.Count > 0) throw new SchemaException(errs);
                return result;

            default:
                return node;
        }
    }

    /// <summary>Converts this schema definition into a standard JSON Schema object.</summary>
    public JsonObject ToJsonSchema()
    {
        var o = new JsonObject { ["type"] = Kind == "number" && _intOnly ? "integer" : Kind };
        if (!string.IsNullOrEmpty(Description)) o["description"] = Description;
        if (Kind == "object")
        {
            var props = new JsonObject();
            var req = new JsonArray();
            foreach (var (k, v) in _shape)
            {
                props[k] = v.ToJsonSchema();
                if (!v._optional) req.Add(k);
            }
            o["properties"] = props;
            o["required"] = req;
        }
        return o;
    }
}

/// <summary>Zero-dependency authentication helper (PBKDF2-SHA256 + HMAC-SHA256 tokens with revocation and brute-force lockout).</summary>
public sealed class DjongAuth
{
    private readonly byte[] _secret;
    private readonly ConcurrentDictionary<string, long> _revokedTokens = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, (int Count, long LockoutUntil)> _loginAttempts = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Initializes an authentication helper with the given HMAC signing <paramref name="secret"/> (or a random 32-byte key).</summary>
    public DjongAuth(string? secret = null)
    {
        _secret = Encoding.UTF8.GetBytes(secret ?? Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
    }

    /// <summary>Hashes a plaintext password using PBKDF2-SHA256 with a random 16-byte salt.</summary>
    public string HashPassword(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, 100_000, HashAlgorithmName.SHA256, 32);
        return $"pbkdf2${Convert.ToHexString(salt)}${Convert.ToHexString(hash)}";
    }

    /// <summary>Verifies a plaintext password against a stored PBKDF2-SHA256 hash using constant-time comparison.</summary>
    public bool VerifyPassword(string password, string stored)
    {
        if (string.IsNullOrEmpty(password) || string.IsNullOrEmpty(stored)) return false;
        var parts = stored.Split('$');
        if (parts.Length != 3 || parts[0] != "pbkdf2") return false;
        try
        {
            var salt = Convert.FromHexString(parts[1]);
            var expected = Convert.FromHexString(parts[2]);
            if (salt.Length == 0 || expected.Length == 0) return false;
            var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, 100_000, HashAlgorithmName.SHA256, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>Signs a payload as an HMAC-SHA256 token, automatically attaching <c>exp</c> and a unique <c>jti</c>.</summary>
    public string SignToken(Dictionary<string, object?> payload, int ttlSeconds = 86400)
    {
        var body = new Dictionary<string, object?>(payload) { ["exp"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + ttlSeconds };
        if (!body.TryGetValue("jti", out var existingJti) || existingJti is null || string.IsNullOrWhiteSpace(existingJti.ToString()))
        {
            body["jti"] = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        }
        var raw = Base64Url(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(body)));
        using var hmac = new HMACSHA256(_secret);
        var sig = Base64Url(hmac.ComputeHash(Encoding.ASCII.GetBytes(raw)));
        return $"{raw}.{sig}";
    }

    /// <summary>Verifies an HMAC-SHA256 token signature, expiration, and revocation status.</summary>
    public JsonObject? VerifyToken(string token)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        var parts = token.Split('.', 2);
        if (parts.Length != 2) return null;
        using var hmac = new HMACSHA256(_secret);
        var expected = Base64Url(hmac.ComputeHash(Encoding.ASCII.GetBytes(parts[0])));
        if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(parts[1])))
            return null;
        try
        {
            var json = Encoding.UTF8.GetString(FromBase64Url(parts[0]));
            var node = JsonNode.Parse(json) as JsonObject;
            if (node is null) return null;
            var exp = node["exp"]?.GetValue<long>() ?? 0;
            if (exp < DateTimeOffset.UtcNow.ToUnixTimeSeconds()) return null;
            var jti = node["jti"]?.GetValue<string>();
            if (!string.IsNullOrEmpty(jti) && IsRevoked(jti)) return null;
            return node;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Revokes a token by either its full signed token string or its <c>jti</c> identifier.</summary>
    public bool RevokeToken(string tokenOrJti)
    {
        if (string.IsNullOrWhiteSpace(tokenOrJti)) return false;

        if (tokenOrJti.Contains('.'))
        {
            var parts = tokenOrJti.Split('.', 2);
            try
            {
                var json = Encoding.UTF8.GetString(FromBase64Url(parts[0]));
                if (JsonNode.Parse(json) is JsonObject node)
                {
                    var jti = node["jti"]?.GetValue<string>();
                    if (string.IsNullOrWhiteSpace(jti)) return false;
                    var exp = node["exp"]?.GetValue<long>() ?? long.MaxValue;
                    _revokedTokens[jti] = exp;
                    return true;
                }
            }
            catch
            {
                return false;
            }
            return false;
        }

        _revokedTokens[tokenOrJti] = long.MaxValue;
        return true;
    }

    /// <summary>Returns <c>true</c> when the given token identifier (<c>jti</c>) has been revoked.</summary>
    public bool IsRevoked(string jti) =>
        !string.IsNullOrWhiteSpace(jti) && _revokedTokens.ContainsKey(jti);

    /// <summary>
    /// Records a failed login attempt for <paramref name="key"/> (such as username or client IP).
    /// Locks out the key for <paramref name="lockoutSeconds"/> once <paramref name="maxAttempts"/> is reached.
    /// Returns <c>true</c> if the key is now locked out.
    /// </summary>
    public bool RecordFailedLogin(string key, int maxAttempts = 5, int lockoutSeconds = 900)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var state = _loginAttempts.AddOrUpdate(
            key,
            _ => (1, 1 >= maxAttempts ? now + lockoutSeconds : 0L),
            (_, prev) =>
            {
                if (prev.LockoutUntil > now) return prev;
                var nextCount = prev.LockoutUntil > 0 && prev.LockoutUntil <= now ? 1 : prev.Count + 1;
                var lockedUntil = nextCount >= maxAttempts ? now + lockoutSeconds : 0L;
                return (nextCount, lockedUntil);
            });
        return state.LockoutUntil > now;
    }

    /// <summary>Returns <c>true</c> if <paramref name="key"/> is currently locked out from logging in.</summary>
    public bool IsLockedOut(string key)
    {
        if (!_loginAttempts.TryGetValue(key, out var state)) return false;
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (state.LockoutUntil > now) return true;
        if (state.LockoutUntil > 0) _loginAttempts.TryRemove(key, out _);
        return false;
    }

    /// <summary>Clears recorded failed login attempts and any active lockout for <paramref name="key"/>.</summary>
    public void ResetLoginAttempts(string key) => _loginAttempts.TryRemove(key, out _);

    /// <summary>Encodes bytes as an unpadded URL-safe Base64 string.</summary>
    private static string Base64Url(byte[] data) =>
        Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>Decodes an unpadded URL-safe Base64 string back into raw bytes.</summary>
    private static byte[] FromBase64Url(string input)
    {
        var s = input.Replace('-', '+').Replace('_', '/');
        s += (s.Length % 4) switch { 2 => "==", 3 => "=", _ => "" };
        return Convert.FromBase64String(s);
    }
}

/// <summary>Per-request context passed through middleware and route handlers.</summary>
public sealed class DjongContext
{
    public string Method { get; }
    public string RawPath { get; }
    public string Path { get; }
    public Dictionary<string, string> Query { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Headers { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Params { get; } = new(StringComparer.OrdinalIgnoreCase);
    public byte[] RawBody { get; }
    public JsonNode? Body { get; set; }
    public string ClientIp { get; }

    public int Status { get; set; } = 200;
    public Dictionary<string, string> ResHeaders { get; } = new(StringComparer.OrdinalIgnoreCase);
    public byte[] ResBody { get; set; } = [];
    public bool Sent { get; set; }

    /// <summary>Initializes a new request context from HTTP method, raw URL path, headers, body bytes, and client IP.</summary>
    public DjongContext(string method, string rawPath, Dictionary<string, string>? headers = null, byte[]? rawBody = null, string clientIp = "127.0.0.1")
    {
        Method = method.ToUpperInvariant();
        RawPath = rawPath;
        var qIdx = rawPath.IndexOf('?');
        Path = qIdx >= 0 ? rawPath[..qIdx] : rawPath;
        if (qIdx >= 0)
        {
            var qs = HttpUtility.ParseQueryString(rawPath[(qIdx + 1)..]);
            foreach (string? k in qs.AllKeys)
            {
                if (k is not null) Query[k] = qs[k] ?? "";
            }
        }
        if (headers is not null)
        {
            foreach (var kv in headers) Headers[kv.Key.ToLowerInvariant()] = kv.Value;
        }
        RawBody = rawBody ?? [];
        ClientIp = clientIp;
    }

    /// <summary>Serializes <paramref name="data"/> as UTF-8 JSON and sets the response status code.</summary>
    public void Json(object? data, int status = 200)
    {
        Status = status;
        ResHeaders["content-type"] = "application/json; charset=utf-8";
        ResBody = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(data));
        Sent = true;
    }

    /// <summary>Writes a UTF-8 plain-text response with the specified HTTP status code.</summary>
    public void Text(string content, int status = 200)
    {
        Status = status;
        ResHeaders["content-type"] = "text/plain; charset=utf-8";
        ResBody = Encoding.UTF8.GetBytes(content);
        Sent = true;
    }

    public string ResText => Encoding.UTF8.GetString(ResBody);

    /// <summary>Free-form per-request state bag shared between middlewares and handlers (for example the authenticated role).</summary>
    public Dictionary<string, object?> State { get; } = new();

    /// <summary>Alias for <see cref="State"/> for per-request middleware items (such as <c>csp_nonce</c>).</summary>
    public Dictionary<string, object?> Items => State;

    /// <summary>Per-request Content-Security-Policy nonce generated by <see cref="DjongMiddlewares.SecureHeaders"/> when enabled.</summary>
    public string? CspNonce { get; set; }

    /// <summary>Sets a response header after rejecting CR, LF, or NUL bytes to prevent HTTP header injection.</summary>
    public void SetHeader(string name, string value)
    {
        if (string.IsNullOrWhiteSpace(name) || name.AsSpan().IndexOfAny('\r', '\n', '\0') >= 0)
            throw new ArgumentException("Invalid HTTP header name.", nameof(name));
        if (value.AsSpan().IndexOfAny('\r', '\n', '\0') >= 0)
            throw new ArgumentException("Invalid HTTP header value.", nameof(value));
        ResHeaders[name.ToLowerInvariant()] = value;
    }

    /// <summary>Sends a raw binary response with the given content type (used by static file serving).</summary>
    public void Bytes(byte[] data, string contentType, int status = 200)
    {
        Status = status;
        ResHeaders["content-type"] = contentType;
        ResBody = data;
        Sent = true;
    }
}

/// <summary>Middleware delegate that intercepts a request context and optionally invokes <paramref name="next"/>.</summary>
public delegate Task DjongMiddleware(DjongContext ctx, Func<Task> next);

/// <summary>Zero-dependency full-stack .NET 9 application runtime.</summary>
public sealed partial class DjongApp
{
    public string Name { get; }
    private readonly int _maxBodyBytes;
    internal int MaxBodyBytes => _maxBodyBytes;
    private readonly DateTimeOffset _startedAt = DateTimeOffset.UtcNow;
    private readonly List<(string Method, string Pattern, string[] Segments, Func<DjongContext, Task> Handler)> _routes = [];
    private readonly Dictionary<string, (DjongSchema? Schema, Func<JsonNode?, DjongContext, Task<object?>> Handler)> _actions = new();
    private readonly List<(DjongMiddleware Fn, string? Plugin, bool Enabled)> _middlewares = [];
    private readonly Dictionary<string, (Action<DjongApp>? Teardown, bool Enabled)> _plugins = new();

    public DjongAuth Auth { get; }

    /// <summary>Initializes a new <see cref="DjongApp"/> instance with optional signing secret, body size limit, and default security headers.</summary>
    public DjongApp(string name = "DjongNET App", string? secret = null, int maxBodyBytes = 1_048_576, bool autoSecurity = true)
    {
        Name = name;
        _maxBodyBytes = maxBodyBytes;
        Auth = new DjongAuth(secret);
        if (autoSecurity)
        {
            Use(async (ctx, next) =>
            {
                await next();
                ctx.ResHeaders.TryAdd("x-content-type-options", "nosniff");
                ctx.ResHeaders.TryAdd("x-frame-options", "DENY");
                ctx.ResHeaders.TryAdd("referrer-policy", "strict-origin-when-cross-origin");
            });
        }
    }

    /// <summary>Registers a middleware delegate in the request pipeline, optionally associated with a plugin.</summary>
    public DjongApp Use(DjongMiddleware middleware, string? pluginName = null)
    {
        _middlewares.Add((middleware, pluginName, true));
        return this;
    }

    /// <summary>Installs a named plugin by running its setup callback and storing its optional teardown hook.</summary>
    public DjongApp Plugin(string name, Func<DjongApp, Action<DjongApp>?> setup)
    {
        if (_plugins.ContainsKey(name)) Unplug(name);
        var teardown = setup(this);
        _plugins[name] = (teardown, true);
        return this;
    }

    /// <summary>Temporarily disables a registered plugin and its associated middlewares.</summary>
    public bool DisablePlugin(string name)
    {
        if (!_plugins.TryGetValue(name, out var p)) return false;
        _plugins[name] = (p.Teardown, false);
        for (int i = 0; i < _middlewares.Count; i++)
            if (_middlewares[i].Plugin == name) _middlewares[i] = (_middlewares[i].Fn, name, false);
        return true;
    }

    /// <summary>Re-enables a previously disabled plugin and its associated middlewares.</summary>
    public bool EnablePlugin(string name)
    {
        if (!_plugins.TryGetValue(name, out var p)) return false;
        _plugins[name] = (p.Teardown, true);
        for (int i = 0; i < _middlewares.Count; i++)
            if (_middlewares[i].Plugin == name) _middlewares[i] = (_middlewares[i].Fn, name, true);
        return true;
    }

    /// <summary>Removes a plugin, strips its middlewares, and invokes its teardown callback if present.</summary>
    public bool Unplug(string name)
    {
        if (!_plugins.Remove(name, out var p)) return false;
        _middlewares.RemoveAll(m => m.Plugin == name);
        p.Teardown?.Invoke(this);
        return true;
    }

    /// <summary>Registers an asynchronous route handler for the specified HTTP method and path pattern.</summary>
    public DjongApp Route(string method, string pattern, Func<DjongContext, Task> handler)
    {
        var norm = pattern == "/" ? "/" : "/" + pattern.Trim('/');
        var segs = norm == "/" ? Array.Empty<string>() : norm.Trim('/').Split('/');
        _routes.Add((method.ToUpperInvariant(), norm, segs, handler));
        return this;
    }

    /// <summary>Registers a synchronous GET route handler for <paramref name="pattern"/>.</summary>
    public DjongApp Get(string pattern, Action<DjongContext> handler) =>
        Route("GET", pattern, ctx => { handler(ctx); return Task.CompletedTask; });

    /// <summary>Registers a synchronous POST route handler for <paramref name="pattern"/>.</summary>
    public DjongApp Post(string pattern, Action<DjongContext> handler) =>
        Route("POST", pattern, ctx => { handler(ctx); return Task.CompletedTask; });

    /// <summary>Registers a named Zero-API RPC action with optional schema validation.</summary>
    public DjongApp Action(string name, DjongSchema? schema, Func<JsonNode?, DjongContext, object?> handler)
    {
        _actions[name] = (schema, (input, ctx) => Task.FromResult(handler(input, ctx)));
        return this;
    }

    /// <summary>Enables the built-in MCP JSON-RPC endpoint (<c>/__djong/mcp</c>) and <c>/__djong/llms.txt</c> manifest.</summary>
    public DjongApp EnableMcp()
    {
        Get("/__djong/llms.txt", ctx =>
        {
            var sb = new StringBuilder($"# {Name}\n\n## RPC Actions\n");
            foreach (var (k, v) in _actions)
                sb.AppendLine($"- `{k}`: {(string.IsNullOrEmpty(v.Schema?.Description) ? "Registered RPC action" : v.Schema.Description)}");
            ctx.Text(sb.ToString());
        });

        Route("POST", "/__djong/mcp", async ctx =>
        {
            var req = ctx.Body as JsonObject ?? new JsonObject();
            var id = req["id"]?.DeepClone();
            var method = req["method"]?.GetValue<string>() ?? "";
            var prm = req["params"] as JsonObject ?? new JsonObject();

            if (method == "tools/list")
            {
                var tools = new JsonArray();
                foreach (var (k, v) in _actions)
                {
                    tools.Add(new JsonObject
                    {
                        ["name"] = k,
                        ["description"] = string.IsNullOrEmpty(v.Schema?.Description) ? $"Invoke {k}" : v.Schema.Description,
                        ["inputSchema"] = v.Schema?.ToJsonSchema() ?? new JsonObject { ["type"] = "object" }
                    });
                }
                ctx.Json(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = new JsonObject { ["tools"] = tools } });
                return;
            }

            if (method == "tools/call")
            {
                var toolName = prm["name"]?.GetValue<string>() ?? "";
                if (!_actions.TryGetValue(toolName, out var act))
                {
                    ctx.Json(new { jsonrpc = "2.0", id, error = new { code = -32601, message = $"Unknown tool: {toolName}" } }, 404);
                    return;
                }
                try
                {
                    var parsed = act.Schema is not null ? act.Schema.Parse(prm["arguments"]) : prm["arguments"];
                    var res = await act.Handler(parsed, ctx);
                    ctx.Json(new { jsonrpc = "2.0", id, result = new { structuredContent = res } });
                }
                catch (SchemaException ex)
                {
                    ctx.Json(new { jsonrpc = "2.0", id, error = new { code = -32602, message = "Validation failed", data = ex.Errors } }, 400);
                }
                catch
                {
                    ctx.Json(new { jsonrpc = "2.0", id, error = new { code = -32000, message = "Internal server error" } }, 500);
                }
                return;
            }

            ctx.Json(new { jsonrpc = "2.0", id, error = new { code = -32601, message = "Method not found" } }, 404);
        });
        return this;
    }

    /// <summary>Exports rows to CSV with spreadsheet formula-injection neutralization.</summary>
    public static string ToCsv(IEnumerable<Dictionary<string, object?>> rows)
    {
        var list = rows.ToList();
        if (list.Count == 0) return "";
        var keys = list[0].Keys.ToList();
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", keys));
        foreach (var row in list)
        {
            var vals = keys.Select(k =>
            {
                var s = row.TryGetValue(k, out var v) && v is not null ? v.ToString()! : "";
                if (s.Length > 0 && "=+-@\t\r".Contains(s[0])) s = "'" + s;
                return s.Contains(',') || s.Contains('"') || s.Contains('\n') ? $"\"{s.Replace("\"", "\"\"")}\"" : s;
            });
            sb.AppendLine(string.Join(",", vals));
        }
        return sb.ToString();
    }

    /// <summary>Executes the middleware pipeline and dispatches a synthetic or live HTTP request through the application.</summary>
    public async Task<DjongContext> HandleAsync(string method, string rawPath, Dictionary<string, string>? headers = null, byte[]? rawBody = null, string clientIp = "127.0.0.1")
    {
        var ctx = new DjongContext(method, rawPath, headers, rawBody, clientIp);
        if (ctx.RawBody.Length > _maxBodyBytes)
        {
            ctx.Json(new { ok = false, error = "Payload too large" }, 413);
            return ctx;
        }

        if (ctx.RawBody.Length > 0 && ctx.Headers.TryGetValue("content-type", out var ct) && ct.Contains("application/json", StringComparison.OrdinalIgnoreCase))
        {
            try { ctx.Body = JsonNode.Parse(ctx.RawBody); }
            catch
            {
                ctx.Json(new { ok = false, error = "Invalid JSON body" }, 400);
                return ctx;
            }
        }

        var active = _middlewares.Where(m => m.Enabled).Select(m => m.Fn).ToList();

        async Task Terminal()
        {
            if (ctx.Method == "GET" && ctx.Path == "/__djong/health")
            {
                ctx.Json(new
                {
                    ok = true,
                    name = Name,
                    uptimeSeconds = Math.Round((DateTimeOffset.UtcNow - _startedAt).TotalSeconds, 2),
                    routes = _routes.Count,
                    actions = _actions.Keys.ToArray()
                });
                return;
            }

            if (ctx.Method == "GET" && ctx.Path == "/__djong/client.js")
            {
                ctx.Bytes(Encoding.UTF8.GetBytes(ClientRuntimeJs), "application/javascript; charset=utf-8");
                return;
            }

            if (ctx.Method == "GET" && ctx.Path == "/__djong/live")
            {
                var channel = ctx.Query.GetValueOrDefault("channel", "*");
                var sb = new StringBuilder();
                sb.Append(LiveHub.FormatEvent("connected", new
                {
                    app = Name,
                    channel,
                    subscribers = Live.SubscriberCount
                }));
                foreach (var frame in Live.GetRecentFrames(channel))
                    sb.Append(frame);

                ctx.ResHeaders["cache-control"] = "no-cache";
                ctx.ResHeaders["connection"] = "keep-alive";
                ctx.Bytes(Encoding.UTF8.GetBytes(sb.ToString()), "text/event-stream; charset=utf-8");
                return;
            }

            if (ctx.Method == "GET" && ctx.Path == "/__djong/studio")
            {
                if (string.Equals(Environment.GetEnvironmentVariable("DJONG_ENV"), "production", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Json(new { ok = false, error = "Not found" }, 404);
                    return;
                }
                ctx.Bytes(Encoding.UTF8.GetBytes(RenderStudioHtml()), "text/html; charset=utf-8");
                return;
            }

            if (ctx.Method == "POST" && ctx.Path.StartsWith("/__djong/rpc/", StringComparison.Ordinal))
            {
                var actionName = ctx.Path["/__djong/rpc/".Length..];
                if (!_actions.TryGetValue(actionName, out var act))
                {
                    ctx.Json(new { ok = false, error = $"Unknown action: {actionName}" }, 404);
                    return;
                }
                try
                {
                    var parsed = act.Schema is not null ? act.Schema.Parse(ctx.Body) : ctx.Body;
                    var result = await act.Handler(parsed, ctx);
                    ctx.Json(new { ok = true, data = result });
                }
                catch (SchemaException ex)
                {
                    ctx.Json(new { ok = false, errors = ex.Errors }, 400);
                }
                return;
            }

            var clean = ctx.Path == "/" ? "/" : "/" + ctx.Path.Trim('/');
            var parts = clean == "/" ? Array.Empty<string>() : clean.Trim('/').Split('/');
            foreach (var r in _routes)
            {
                if (r.Method != ctx.Method && r.Method != "ALL") continue;
                var prms = new Dictionary<string, string>();
                var ok = true;
                var matched = false;
                for (int i = 0; i < r.Segments.Length; i++)
                {
                    var seg = r.Segments[i];
                    if (seg == "*") { prms["*"] = string.Join("/", parts[i..]); matched = true; break; }
                    if (i >= parts.Length) { ok = false; break; }
                    if (seg.StartsWith(':')) prms[seg[1..]] = parts[i];
                    else if (seg != parts[i]) { ok = false; break; }
                }
                if (matched || (ok && parts.Length == r.Segments.Length))
                {
                    foreach (var kv in prms) ctx.Params[kv.Key] = kv.Value;
                    await r.Handler(ctx);
                    return;
                }
            }

            if (!ctx.Sent) ctx.Json(new { ok = false, error = "Not found" }, 404);
        }

        async Task Dispatch(int idx)
        {
            if (idx < active.Count) await active[idx](ctx, () => Dispatch(idx + 1));
            else await Terminal();
        }

        try { await Dispatch(0); }
        catch { ctx.Json(new { ok = false, error = "Internal server error" }, 500); }

        return ctx;
    }

    private const string ClientRuntimeJs = """
// DjongNET Reactive Signals & Zero-API RPC Micro-Client
let _activeEffect = null;

export function signal(initialValue) {
  let _value = initialValue;
  const _subs = new Set();
  return {
    get value() {
      if (_activeEffect) _subs.add(_activeEffect);
      return _value;
    },
    set value(next) {
      if (Object.is(_value, next)) return;
      _value = next;
      for (const fn of Array.from(_subs)) fn();
    },
    peek() {
      return _value;
    },
    subscribe(fn) {
      _subs.add(fn);
      return () => _subs.delete(fn);
    }
  };
}

export function effect(fn) {
  const run = () => {
    const prev = _activeEffect;
    _activeEffect = run;
    try { fn(); } finally { _activeEffect = prev; }
  };
  run();
  return () => { _activeEffect = null; };
}

export function computed(fn) {
  const out = signal(undefined);
  effect(() => { out.value = fn(); });
  return {
    get value() { return out.value; },
    peek() { return out.peek(); },
    subscribe(listener) { return out.subscribe(listener); }
  };
}

export async function call(action, input = {}) {
  const res = await fetch('/__djong/rpc/' + encodeURIComponent(action), {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: JSON.stringify(input)
  });
  const json = await res.json();
  if (!res.ok || !json.ok) {
    const msg = json.error || (json.errors ? JSON.stringify(json.errors) : 'RPC call failed');
    throw new Error(msg);
  }
  return json.data;
}

if (typeof globalThis !== 'undefined') {
  globalThis.Djong = { signal, computed, effect, call };
}
""";

    /// <summary>Renders the built-in DjongNET Studio inspection HTML page.</summary>
    private string RenderStudioHtml()
    {
        static string enc(string? s) => WebUtility.HtmlEncode(s ?? "");
        var uptime = Math.Round((DateTimeOffset.UtcNow - _startedAt).TotalSeconds, 2);
        var envName = Environment.GetEnvironmentVariable("DJONG_ENV") ?? "development";

        var routesRows = new StringBuilder();
        if (_routes.Count == 0)
        {
            routesRows.Append("<tr><td colspan=\"2\" class=\"muted\">No custom routes registered</td></tr>");
        }
        else
        {
            foreach (var r in _routes)
                routesRows.Append($"<tr><td><span class=\"badge\">{enc(r.Method)}</span></td><td><code>{enc(r.Pattern)}</code></td></tr>");
        }

        var actionsRows = new StringBuilder();
        if (_actions.Count == 0)
        {
            actionsRows.Append("<tr><td colspan=\"2\" class=\"muted\">No RPC actions registered</td></tr>");
        }
        else
        {
            foreach (var (k, v) in _actions)
            {
                var desc = string.IsNullOrEmpty(v.Schema?.Description) ? "Registered RPC action" : v.Schema.Description;
                actionsRows.Append($"<tr><td><code>{enc(k)}</code></td><td>{enc(desc)}</td></tr>");
            }
        }

        var pluginsRows = new StringBuilder();
        if (_plugins.Count == 0)
        {
            pluginsRows.Append("<tr><td colspan=\"2\" class=\"muted\">No plugins installed</td></tr>");
        }
        else
        {
            foreach (var (k, v) in _plugins)
            {
                var statusCls = v.Enabled ? "ok" : "off";
                var statusLabel = v.Enabled ? "enabled" : "disabled";
                pluginsRows.Append($"<tr><td><code>{enc(k)}</code></td><td><span class=\"pill {statusCls}\">{statusLabel}</span></td></tr>");
            }
        }

        return $$"""
<!doctype html>
<html lang="en">
<head>
  <meta charset="utf-8" />
  <meta name="viewport" content="width=device-width, initial-scale=1" />
  <title>{{enc(Name)}} - DjongNET Studio</title>
  <style>
    :root { --bg: #0b1120; --surface: #0f172a; --border: #1e293b; --text: #e2e8f0; --muted: #94a3b8; --accent: #38bdf8; --ok: #34d399; --off: #f87171; }
    * { box-sizing: border-box; }
    body { margin: 0; font-family: system-ui, -apple-system, Segoe UI, Roboto, sans-serif; background: var(--bg); color: var(--text); padding: 28px; line-height: 1.5; }
    .wrap { max-width: 1080px; margin: 0 auto; }
    header { display: flex; justify-content: space-between; align-items: center; flex-wrap: wrap; gap: 12px; padding-bottom: 18px; margin-bottom: 24px; border-bottom: 1px solid var(--border); }
    h1 { margin: 0; font-size: 24px; color: #f8fafc; }
    .meta { display: flex; gap: 10px; flex-wrap: wrap; align-items: center; font-size: 13px; color: var(--muted); }
    .grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(300px, 1fr)); gap: 18px; }
    .card { background: var(--surface); border: 1px solid var(--border); border-radius: 12px; padding: 18px; }
    .card h2 { margin: 0 0 12px; font-size: 16px; color: #f8fafc; }
    table { width: 100%; border-collapse: collapse; font-size: 13px; }
    th, td { text-align: left; padding: 8px 10px; border-bottom: 1px solid var(--border); }
    th { color: var(--muted); font-weight: 600; }
    tbody tr:last-child td { border-bottom: none; }
    code { font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace; color: #7dd3fc; font-size: 12.5px; }
    .badge { display: inline-block; padding: 2px 7px; border-radius: 6px; font-size: 11px; font-weight: 700; background: rgba(56, 189, 248, 0.14); color: var(--accent); }
    .pill { display: inline-block; padding: 2px 8px; border-radius: 999px; font-size: 11px; font-weight: 600; }
    .pill.ok { background: rgba(52, 211, 153, 0.14); color: var(--ok); }
    .pill.off { background: rgba(248, 113, 113, 0.14); color: var(--off); }
    .muted { color: var(--muted); }
    .links { display: flex; gap: 8px; flex-wrap: wrap; margin-top: 10px; }
    .links a { color: var(--accent); text-decoration: none; font-size: 12.5px; border: 1px solid var(--border); padding: 4px 10px; border-radius: 8px; }
    .links a:hover { border-color: var(--accent); }
  </style>
</head>
<body>
  <div class="wrap">
    <header>
      <div>
        <h1>{{enc(Name)}} Studio</h1>
        <div class="links">
          <a href="/__djong/health">Health JSON</a>
          <a href="/__djong/client.js">Client Signals JS</a>
          <a href="/__djong/live">Live SSE</a>
          <a href="/__djong/metrics">Prometheus Metrics</a>
        </div>
      </div>
      <div class="meta">
        <span class="pill ok">HEALTHY</span>
        <span>ENV: <code>{{enc(envName)}}</code></span>
        <span>Uptime: <code>{{uptime}}s</code></span>
      </div>
    </header>
    <div class="grid">
      <section class="card">
        <h2>Routes ({{_routes.Count}})</h2>
        <table>
          <thead><tr><th>Method</th><th>Pattern</th></tr></thead>
          <tbody>{{routesRows}}</tbody>
        </table>
      </section>
      <section class="card">
        <h2>RPC Actions ({{_actions.Count}})</h2>
        <table>
          <thead><tr><th>Action</th><th>Description</th></tr></thead>
          <tbody>{{actionsRows}}</tbody>
        </table>
      </section>
      <section class="card">
        <h2>Plugins ({{_plugins.Count}})</h2>
        <table>
          <thead><tr><th>Name</th><th>Status</th></tr></thead>
          <tbody>{{pluginsRows}}</tbody>
        </table>
      </section>
    </div>
  </div>
</body>
</html>
""";
    }
}
