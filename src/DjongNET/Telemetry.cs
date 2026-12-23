using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace DjongNET;

/// <summary>Zero-dependency HTTP telemetry collector with Prometheus text exposition output.</summary>
public sealed class DjongTelemetry
{
    private readonly DateTimeOffset _startedAt = DateTimeOffset.UtcNow;
    private readonly ConcurrentDictionary<(string Method, string Path, int Status), long> _requests = new();
    private long _totalRequests;
    private long _totalErrors;
    private double _durationMsSum;
    private readonly object _sumGate = new();

    /// <summary>Total number of HTTP requests observed by the telemetry middleware.</summary>
    public long TotalRequests => Interlocked.Read(ref _totalRequests);

    /// <summary>Total number of HTTP responses with status code 400 or higher.</summary>
    public long TotalErrors => Interlocked.Read(ref _totalErrors);

    /// <summary>Creates a middleware that records per-request counts, error totals, and latency.</summary>
    public DjongMiddleware Middleware() => async (ctx, next) =>
    {
        var sw = Stopwatch.StartNew();
        try
        {
            await next();
        }
        finally
        {
            sw.Stop();
            Record(ctx.Method, ctx.Path, ctx.Status, sw.Elapsed.TotalMilliseconds);
        }
    };

    /// <summary>Records a single completed HTTP request observation.</summary>
    public void Record(string method, string path, int status, double durationMs)
    {
        Interlocked.Increment(ref _totalRequests);
        if (status >= 400) Interlocked.Increment(ref _totalErrors);

        _requests.AddOrUpdate((method.ToUpperInvariant(), path, status), 1L, (_, prev) => prev + 1L);

        lock (_sumGate)
        {
            _durationMsSum += Math.Max(0, durationMs);
        }
    }

    /// <summary>Resets all collected telemetry counters.</summary>
    public void Reset()
    {
        _requests.Clear();
        Interlocked.Exchange(ref _totalRequests, 0);
        Interlocked.Exchange(ref _totalErrors, 0);
        lock (_sumGate) _durationMsSum = 0;
    }

    /// <summary>Renders collected metrics in Prometheus text exposition format (version 0.0.4).</summary>
    public string RenderPrometheus()
    {
        var sb = new StringBuilder();
        var inv = CultureInfo.InvariantCulture;

        sb.AppendLine("# HELP djong_http_requests_total Total HTTP requests handled by DjongNET.");
        sb.AppendLine("# TYPE djong_http_requests_total counter");
        foreach (var kv in _requests.OrderBy(k => k.Key.Path, StringComparer.Ordinal).ThenBy(k => k.Key.Method, StringComparer.Ordinal).ThenBy(k => k.Key.Status))
        {
            sb.Append("djong_http_requests_total{method=\"")
              .Append(EscapeLabel(kv.Key.Method))
              .Append("\",path=\"")
              .Append(EscapeLabel(kv.Key.Path))
              .Append("\",status=\"")
              .Append(kv.Key.Status)
              .Append("\"} ")
              .AppendLine(kv.Value.ToString(inv));
        }

        sb.AppendLine("# HELP djong_http_errors_total Total HTTP responses with status >= 400.");
        sb.AppendLine("# TYPE djong_http_errors_total counter");
        sb.Append("djong_http_errors_total ").AppendLine(TotalErrors.ToString(inv));

        double sum;
        lock (_sumGate) sum = _durationMsSum;

        sb.AppendLine("# HELP djong_http_request_duration_ms_sum Cumulative HTTP request duration in milliseconds.");
        sb.AppendLine("# TYPE djong_http_request_duration_ms_sum counter");
        sb.Append("djong_http_request_duration_ms_sum ").AppendLine(sum.ToString("F3", inv));

        sb.AppendLine("# HELP djong_http_request_duration_ms_count Total count of timed HTTP requests.");
        sb.AppendLine("# TYPE djong_http_request_duration_ms_count counter");
        sb.Append("djong_http_request_duration_ms_count ").AppendLine(TotalRequests.ToString(inv));

        var uptime = Math.Max(0, (DateTimeOffset.UtcNow - _startedAt).TotalSeconds);
        sb.AppendLine("# HELP djong_process_uptime_seconds Process uptime in seconds.");
        sb.AppendLine("# TYPE djong_process_uptime_seconds gauge");
        sb.Append("djong_process_uptime_seconds ").AppendLine(uptime.ToString("F2", inv));

        var mem = GC.GetTotalMemory(false);
        sb.AppendLine("# HELP djong_process_memory_bytes Managed heap bytes currently allocated.");
        sb.AppendLine("# TYPE djong_process_memory_bytes gauge");
        sb.Append("djong_process_memory_bytes ").AppendLine(mem.ToString(inv));

        return sb.ToString();
    }

    /// <summary>Escapes backslashes, quotes, and newlines for Prometheus label values.</summary>
    private static string EscapeLabel(string value) =>
        value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n");
}
