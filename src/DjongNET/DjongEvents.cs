using System.Text.RegularExpressions;

namespace DjongNET;

/// <summary>
/// Zero-dependency event bus with wildcard subscriptions.
/// Event names are dot separated. In a pattern, <c>*</c> matches exactly one segment and <c>**</c> matches any number of segments.
/// A bare <c>*</c> or <c>**</c> subscribes to every event.
/// </summary>
public sealed class DjongEvents
{
    private readonly object _gate = new();
    private readonly List<(string Pattern, Regex Rx, Func<string, object?, Task> Handler)> _subs = [];

    /// <summary>Compiles a dot-delimited wildcard event pattern into a regular expression.</summary>
    private static Regex Compile(string pattern)
    {
        if (pattern is "*" or "**") return new Regex("^.*$", RegexOptions.Compiled | RegexOptions.Singleline);
        // Escape first, then re-introduce the wildcard tokens.
        var esc = Regex.Escape(pattern).Replace(@"\*\*", "\u0001").Replace(@"\*", "[^.]+").Replace("\u0001", ".*");
        return new Regex("^" + esc + "$", RegexOptions.Compiled);
    }

    /// <summary>Subscribes an async handler to an event name or wildcard pattern.</summary>
    public DjongEvents On(string pattern, Func<string, object?, Task> handler)
    {
        lock (_gate) _subs.Add((pattern, Compile(pattern), handler));
        return this;
    }

    /// <summary>Subscribes a synchronous handler to an event name or wildcard pattern.</summary>
    public DjongEvents On(string pattern, Action<string, object?> handler) =>
        On(pattern, (n, p) => { handler(n, p); return Task.CompletedTask; });

    /// <summary>Removes every subscription registered with exactly this pattern. Returns how many were removed.</summary>
    public int Off(string pattern)
    {
        lock (_gate) return _subs.RemoveAll(s => s.Pattern == pattern);
    }

    /// <summary>Emits an event to every matching subscriber and returns the number of handlers invoked.</summary>
    public async Task<int> EmitAsync(string name, object? payload = null)
    {
        List<Func<string, object?, Task>> targets;
        lock (_gate) targets = _subs.Where(s => s.Rx.IsMatch(name)).Select(s => s.Handler).ToList();
        foreach (var h in targets) await h(name, payload);
        return targets.Count;
    }

    /// <summary>Total number of active subscriptions.</summary>
    public int Count { get { lock (_gate) return _subs.Count; } }
}
