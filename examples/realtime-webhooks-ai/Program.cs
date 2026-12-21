using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using DjongNET;

// DjongNET Realtime SSE, Webhooks, AI Client, Circuit Breaker & Telemetry Example.
// Zero external dependencies.
// Demonstrates:
//  - app.Live Server-Sent Events (SSE) hub served at GET /__djong/live
//  - DjongWebhooks HMAC-SHA256 signing, replay-safe verification, and SSRF validation
//  - DjongAI OpenAI-compatible chat completions (with local zero-dependency fallback transport)
//  - CircuitBreaker (CLOSED / OPEN / HALF_OPEN) protecting outbound AI calls
//  - app.EnableTelemetry() exposing Prometheus metrics at GET /__djong/metrics
//  - Built-in development dashboard at GET /__djong/studio

var app = new DjongApp("DjongNET Realtime Webhooks AI Demo");

// 1. Enable Prometheus telemetry middleware + GET /__djong/metrics.
app.EnableTelemetry("/__djong/metrics");

// 2. Configure HMAC-SHA256 webhook signer/verifier.
var webhooks = new DjongWebhooks(
    Environment.GetEnvironmentVariable("WEBHOOK_SECRET") ?? "demo-webhook-secret");

// 3. Configure CircuitBreaker (trips OPEN after 2 consecutive failures, 15s cooldown).
var aiBreaker = new CircuitBreaker(
    failureThreshold: 2,
    resetTimeout: TimeSpan.FromSeconds(15),
    halfOpenMaxSuccesses: 1);

// 4. Configure DjongAI. Uses live OpenAI-compatible API when OPENAI_API_KEY / DJONG_AI_KEY is set,
//    or a deterministic zero-dependency local transport so the sample runs out of the box.
var apiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY")
    ?? Environment.GetEnvironmentVariable("DJONG_AI_KEY")
    ?? "";

Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> localTransport = async (req, ct) =>
{
    var bodyText = req.Content is not null ? await req.Content.ReadAsStringAsync(ct) : "{}";
    var parsed = JsonNode.Parse(bodyText) as JsonObject;
    var model = parsed?["model"]?.GetValue<string>() ?? "gpt-4o-mini";
    var messages = parsed?["messages"] as JsonArray;
    var lastContent = messages is { Count: > 0 }
        ? messages[messages.Count - 1]?["content"]?.GetValue<string>() ?? ""
        : "";

    // Include "fail" in the prompt to simulate an upstream outage and trip the circuit breaker.
    if (lastContent.Contains("fail", StringComparison.OrdinalIgnoreCase))
    {
        return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
        {
            Content = new StringContent(
                JsonSerializer.Serialize(new { error = new { message = "Simulated upstream AI outage" } }),
                Encoding.UTF8,
                "application/json")
        };
    }

    var reply = new
    {
        model,
        choices = new[]
        {
            new
            {
                message = new
                {
                    role = "assistant",
                    content = $"[local-demo-ai] Echo summary: {lastContent}"
                }
            }
        }
    };

    return new HttpResponseMessage(HttpStatusCode.OK)
    {
        Content = new StringContent(JsonSerializer.Serialize(reply), Encoding.UTF8, "application/json")
    };
};

var ai = new DjongAI(
    apiKey: apiKey,
    baseUrl: Environment.GetEnvironmentVariable("OPENAI_BASE_URL") ?? "https://api.openai.com/v1",
    defaultModel: Environment.GetEnvironmentVariable("OPENAI_MODEL") ?? "gpt-4o-mini",
    transport: string.IsNullOrWhiteSpace(apiKey) ? localTransport : null);

// Seed an initial SSE event on the "alerts" channel so GET /__djong/live?channel=alerts replays it immediately.
app.Live.Publish("system.ready", new
{
    service = app.Name,
    timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
}, channel: "alerts", id: "1");

// Index route linking to Studio, SSE Live stream, Prometheus metrics, and demo endpoints.
app.Get("/", ctx =>
{
    ctx.Json(new
    {
        ok = true,
        name = app.Name,
        studio = "/__djong/studio",
        metrics = "/__djong/metrics",
        liveSse = "/__djong/live?channel=alerts",
        circuitState = aiBreaker.State.ToString(),
        endpoints = new[]
        {
            "POST /live/publish",
            "POST /webhooks/sign",
            "POST /webhooks/receive",
            "POST /ai/ask",
            "POST /ai/circuit/reset"
        }
    });
});

// Publish a realtime SSE event to app.Live.
app.Post("/live/publish", ctx =>
{
    var body = ctx.Body as JsonObject;
    var channel = body?["channel"]?.GetValue<string>() ?? "alerts";
    var eventName = body?["event"]?.GetValue<string>() ?? "notification";
    object? data = body?["data"] ?? JsonValue.Create("Hello from DjongNET LiveHub");

    var notified = app.Live.Publish(eventName, data, channel: channel);
    ctx.Json(new
    {
        ok = true,
        channel,
        eventName,
        notifiedSubscribers = notified,
        streamUrl = $"/__djong/live?channel={Uri.EscapeDataString(channel)}"
    });
});

// Sign an outbound webhook payload and validate its target URL with DjongSecurity.IsSafeExternalUrl().
app.Post("/webhooks/sign", ctx =>
{
    var body = ctx.Body as JsonObject;
    var targetUrl = body?["targetUrl"]?.GetValue<string>() ?? "https://example.com/webhooks/djong";
    if (!DjongSecurity.IsSafeExternalUrl(targetUrl))
    {
        ctx.Json(new { ok = false, error = $"Unsafe webhook target URL blocked by SSRF guard: {targetUrl}" }, 400);
        return;
    }

    var payload = body?["payload"]?.ToJsonString()
        ?? JsonSerializer.Serialize(new { @event = "order.paid", amount = 4200 });
    var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    var signature = webhooks.Sign(payload, timestamp);

    ctx.Json(new
    {
        ok = true,
        targetUrl,
        payload,
        timestamp,
        signature,
        headers = new Dictionary<string, string>
        {
            ["X-Djong-Timestamp"] = timestamp.ToString(),
            ["X-Djong-Signature"] = signature
        }
    });
});

// Verify an incoming HMAC-SHA256 webhook and broadcast verified payloads to app.Live.
app.Post("/webhooks/receive", ctx =>
{
    if (!ctx.Headers.TryGetValue("x-djong-timestamp", out var tsRaw)
        || !long.TryParse(tsRaw, out var timestamp)
        || !ctx.Headers.TryGetValue("x-djong-signature", out var signature)
        || string.IsNullOrWhiteSpace(signature))
    {
        ctx.Json(new { ok = false, error = "Missing X-Djong-Timestamp or X-Djong-Signature header." }, 400);
        return;
    }

    var rawPayload = Encoding.UTF8.GetString(ctx.RawBody);
    if (!webhooks.Verify(rawPayload, signature, timestamp, maxAgeSeconds: 300))
    {
        ctx.Json(new { ok = false, error = "Invalid or expired webhook signature." }, 401);
        return;
    }

    app.Live.Publish("webhook.verified", new
    {
        timestamp,
        payload = ctx.Body ?? JsonValue.Create(rawPayload)
    }, channel: "alerts");

    ctx.Json(new { ok = true, verified = true, timestamp });
});

// Call DjongAI protected by CircuitBreaker; include "fail" in prompt to trip the breaker in local mode.
app.Route("POST", "/ai/ask", async ctx =>
{
    var prompt = (ctx.Body as JsonObject)?["prompt"]?.GetValue<string>()?.Trim()
        ?? "Explain DjongNET in one sentence.";
    if (string.IsNullOrEmpty(prompt))
    {
        ctx.Json(new { ok = false, error = "Prompt is required." }, 400);
        return;
    }

    try
    {
        var result = await aiBreaker.ExecuteAsync(() => ai.ChatAsync(
        [
            new Dictionary<string, string> { ["role"] = "system", ["content"] = "You are a concise engineering assistant." },
            new Dictionary<string, string> { ["role"] = "user", ["content"] = prompt }
        ]));

        app.Live.Publish("ai.completed", new { model = result.Model }, channel: "alerts");
        ctx.Json(new
        {
            ok = true,
            circuitState = aiBreaker.State.ToString(),
            model = result.Model,
            content = result.Content,
            statusCode = result.StatusCode
        });
    }
    catch (CircuitOpenException ex)
    {
        ctx.Json(new
        {
            ok = false,
            error = ex.Message,
            circuitState = aiBreaker.State.ToString(),
            failureCount = aiBreaker.FailureCount
        }, 503);
    }
    catch (Exception ex)
    {
        ctx.Json(new
        {
            ok = false,
            error = ex.Message,
            circuitState = aiBreaker.State.ToString(),
            failureCount = aiBreaker.FailureCount
        }, 502);
    }
});

// Manually reset the AI circuit breaker back to CLOSED.
app.Post("/ai/circuit/reset", ctx =>
{
    aiBreaker.Reset();
    ctx.Json(new
    {
        ok = true,
        circuitState = aiBreaker.State.ToString(),
        failureCount = aiBreaker.FailureCount
    });
});

// Zero-API RPC action visible in GET /__djong/studio.
app.Action("system.status", DjongSchema.Object(new())
    .Describe("Return circuit breaker state and telemetry counters"), (_, _) => new
    {
        circuitState = aiBreaker.State.ToString(),
        failureCount = aiBreaker.FailureCount,
        totalRequests = app.Telemetry.TotalRequests,
        totalErrors = app.Telemetry.TotalErrors,
        liveSubscribers = app.Live.SubscriberCount
    });

var port = int.TryParse(Environment.GetEnvironmentVariable("PORT"), out var p) ? p : 3002;
using var server = app.Listen(port);
Console.WriteLine($"[realtime-webhooks-ai] Listening on {server.Url}");
Console.WriteLine($"[realtime-webhooks-ai] Studio:  {server.Url}/__djong/studio");
Console.WriteLine($"[realtime-webhooks-ai] Metrics: {server.Url}/__djong/metrics");
Console.WriteLine($"[realtime-webhooks-ai] Live:    {server.Url}/__djong/live?channel=alerts");
await server.WaitAsync();
