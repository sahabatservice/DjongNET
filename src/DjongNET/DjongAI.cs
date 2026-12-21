using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace DjongNET;

/// <summary>Result returned by <see cref="DjongAI.ChatAsync"/>.</summary>
/// <param name="Content">Assistant message content extracted from the first choice.</param>
/// <param name="Model">Model identifier reported by the upstream API (or requested model).</param>
/// <param name="StatusCode">HTTP status code returned by the upstream API.</param>
/// <param name="Raw">Full parsed JSON response body, if available.</param>
public sealed record DjongAIResult(string Content, string Model, int StatusCode, JsonNode? Raw);

/// <summary>
/// Zero-SDK OpenAI-compatible chat completions client using <see cref="HttpClient"/>.
/// Enforces <see cref="DjongSecurity.IsSafeExternalUrl"/> by default to prevent SSRF.
/// </summary>
public sealed class DjongAI
{
    private static readonly HttpClient SharedClient = new();

    private readonly string _apiKey;
    private readonly string _baseUrl;
    private readonly string _defaultModel;
    private readonly bool _allowPrivateUrls;
    private readonly HttpClient? _httpClient;
    private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>? _transport;

    /// <summary>Creates a new OpenAI-compatible AI client.</summary>
    /// <param name="apiKey">API bearer token. Falls back to <c>OPENAI_API_KEY</c> or <c>DJONG_AI_KEY</c> environment variables.</param>
    /// <param name="baseUrl">Base API URL (defaults to <c>https://api.openai.com/v1</c>).</param>
    /// <param name="defaultModel">Default model identifier (defaults to <c>gpt-4o-mini</c>).</param>
    /// <param name="allowPrivateUrls">Set to <c>true</c> to allow private/loopback endpoints (such as local Ollama/vLLM).</param>
    /// <param name="httpClient">Optional custom <see cref="HttpClient"/> instance.</param>
    /// <param name="transport">Optional injectable transport delegate for deterministic unit testing.</param>
    public DjongAI(
        string? apiKey = null,
        string baseUrl = "https://api.openai.com/v1",
        string defaultModel = "gpt-4o-mini",
        bool allowPrivateUrls = false,
        HttpClient? httpClient = null,
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>? transport = null)
    {
        _apiKey = apiKey
            ?? Environment.GetEnvironmentVariable("OPENAI_API_KEY")
            ?? Environment.GetEnvironmentVariable("DJONG_AI_KEY")
            ?? "";
        _baseUrl = string.IsNullOrWhiteSpace(baseUrl) ? "https://api.openai.com/v1" : baseUrl.TrimEnd('/');
        _defaultModel = string.IsNullOrWhiteSpace(defaultModel) ? "gpt-4o-mini" : defaultModel;
        _allowPrivateUrls = allowPrivateUrls;
        _httpClient = httpClient;
        _transport = transport;
    }

    /// <summary>
    /// Sends a chat completion request to <c>{baseUrl}/chat/completions</c>.
    /// Enforces <see cref="DjongSecurity.IsSafeExternalUrl"/> unless <paramref name="allowPrivateUrls"/> is <c>true</c>.
    /// </summary>
    /// <param name="messages">Conversation messages (each containing <c>role</c> and <c>content</c>).</param>
    /// <param name="model">Optional model override.</param>
    /// <param name="temperature">Optional sampling temperature.</param>
    /// <param name="maxTokens">Optional maximum completion token limit.</param>
    /// <param name="allowPrivateUrls">Optional per-call override for private/loopback URL allowance.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task<DjongAIResult> ChatAsync(
        List<Dictionary<string, string>> messages,
        string? model = null,
        double? temperature = null,
        int? maxTokens = null,
        bool? allowPrivateUrls = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(messages);

        var endpoint = $"{_baseUrl}/chat/completions";
        var allowPrivate = allowPrivateUrls ?? _allowPrivateUrls;
        if (!allowPrivate && !DjongSecurity.IsSafeExternalUrl(endpoint))
            throw new InvalidOperationException($"Blocked unsafe AI endpoint URL: {endpoint}");

        var requestedModel = string.IsNullOrWhiteSpace(model) ? _defaultModel : model;
        var payload = new Dictionary<string, object?>
        {
            ["model"] = requestedModel,
            ["messages"] = messages
        };
        if (temperature.HasValue) payload["temperature"] = temperature.Value;
        if (maxTokens.HasValue) payload["max_tokens"] = maxTokens.Value;

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
        if (!string.IsNullOrWhiteSpace(_apiKey))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);

        using var response = _transport is not null
            ? await _transport(request, cancellationToken)
            : await (_httpClient ?? SharedClient).SendAsync(request, cancellationToken);

        var bodyText = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"AI request failed with status {(int)response.StatusCode}: {bodyText}", null, response.StatusCode);

        JsonNode? raw = string.IsNullOrWhiteSpace(bodyText) ? null : JsonNode.Parse(bodyText);
        var content = raw?["choices"]?[0]?["message"]?["content"]?.GetValue<string>() ?? "";
        var reportedModel = raw?["model"]?.GetValue<string>() ?? requestedModel;

        return new DjongAIResult(content, reportedModel, (int)response.StatusCode, raw);
    }
}
