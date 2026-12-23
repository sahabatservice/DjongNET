namespace DjongNET;

/// <summary>Batteries-included subsystem properties and helpers on <see cref="DjongApp"/>.</summary>
public sealed partial class DjongApp
{
    private IDjongDb? _db;
    private DjongCache? _cache;
    private DjongJobs? _jobs;
    private DjongI18n? _i18n;
    private DjongEvents? _events;
    private DjongRbac? _rbac;
    private LiveHub? _live;
    private DjongTelemetry? _telemetry;
    private bool _telemetryEnabled;

    /// <summary>Pluggable database store (defaults to in-memory <see cref="DjongDB"/>), created on first access.</summary>
    public IDjongDb Db
    {
        get => _db ??= new DjongDB();
        set => _db = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>Bounded TTL in-memory cache, created on first access.</summary>
    public DjongCache Cache => _cache ??= new DjongCache();

    /// <summary>Background job queue (priority, retry, DLQ), created on first access.</summary>
    public DjongJobs Jobs => _jobs ??= new DjongJobs();

    /// <summary>Multi-locale i18n translator, created on first access.</summary>
    public DjongI18n I18n => _i18n ??= new DjongI18n();

    /// <summary>Wildcard event bus, created on first access.</summary>
    public DjongEvents Events => _events ??= new DjongEvents();

    /// <summary>Role based access control bound to <see cref="Auth"/>, created on first access.</summary>
    public DjongRbac Rbac => _rbac ??= new DjongRbac(Auth);

    /// <summary>Server-Sent Events (SSE) publish/subscribe hub, created on first access.</summary>
    public LiveHub Live => _live ??= new LiveHub();

    /// <summary>HTTP telemetry and Prometheus metrics collector, created on first access.</summary>
    public DjongTelemetry Telemetry => _telemetry ??= new DjongTelemetry();

    /// <summary>
    /// Installs the <see cref="DjongTelemetry"/> middleware and exposes Prometheus metrics at <paramref name="metricsPath"/>
    /// (defaults to <c>GET /__djong/metrics</c>).
    /// </summary>
    public DjongApp EnableTelemetry(string metricsPath = "/__djong/metrics")
    {
        if (!_telemetryEnabled)
        {
            _telemetryEnabled = true;
            Plugin("djong:telemetry", a =>
            {
                a.Use(Telemetry.Middleware(), "djong:telemetry");
                return null;
            });
            Get(metricsPath, ctx =>
            {
                ctx.Bytes(
                    System.Text.Encoding.UTF8.GetBytes(Telemetry.RenderPrometheus()),
                    "text/plain; version=0.0.4; charset=utf-8");
            });
        }
        return this;
    }

    /// <summary>Registers a route that first passes through <see cref="DjongRbac.Require"/> for the given permission.</summary>
    public DjongApp Guarded(string method, string pattern, string permission, Func<DjongContext, Task> handler)
    {
        var gate = Rbac.Require(permission);
        return Route(method, pattern, ctx => gate(ctx, () => handler(ctx)));
    }

    /// <summary>Lists registered routes as <c>METHOD /pattern</c> strings.</summary>
    public IReadOnlyList<string> RouteTable => _routes.Select(r => $"{r.Method} {r.Pattern}").ToList();

    /// <summary>Lists registered RPC action names.</summary>
    public IReadOnlyList<string> ActionNames => _actions.Keys.ToList();

    /// <summary>
    /// Installs the default plugin set: <c>djong:security</c>, <c>djong:rate-limit</c>, <c>djong:cors</c> and <c>djong:logger</c>.
    /// Each can be toggled or removed later through <see cref="DisablePlugin"/> or <see cref="Unplug"/>.
    /// </summary>
    /// <param name="rateLimitMax">Requests allowed per client per window.</param>
    /// <param name="rateLimitWindowSeconds">Window length in seconds.</param>
    /// <param name="cors">CORS options (any origin by default).</param>
    /// <param name="log">Logger sink (console by default).</param>
    /// <param name="csrf">Also enable CSRF protection inside the security plugin.</param>
    public DjongApp UseDefaults(int rateLimitMax = 100, int rateLimitWindowSeconds = 60, DjongCorsOptions? cors = null, Action<string>? log = null, bool csrf = false)
    {
        Plugin("djong:security", a =>
        {
            a.Use(async (ctx, next) =>
            {
                await next();
                // Hardening headers on top of the always-on basics.
                ctx.ResHeaders.TryAdd("strict-transport-security", "max-age=15552000; includeSubDomains");
                ctx.ResHeaders.TryAdd("permissions-policy", "geolocation=(), microphone=(), camera=()");
                ctx.ResHeaders.TryAdd("cross-origin-opener-policy", "same-origin");
            }, "djong:security");
            if (csrf) a.Use(DjongMiddlewares.CsrfProtection(), "djong:security");
            return null;
        });
        Plugin("djong:rate-limit", a => { a.Use(DjongMiddlewares.RateLimit(rateLimitMax, rateLimitWindowSeconds), "djong:rate-limit"); return null; });
        Plugin("djong:cors", a => { a.Use(DjongMiddlewares.Cors(cors), "djong:cors"); return null; });
        Plugin("djong:logger", a => { a.Use(DjongMiddlewares.Logger(log), "djong:logger"); return null; });
        return this;
    }
}
