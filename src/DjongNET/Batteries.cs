using System.Collections.Concurrent;

namespace DjongNET;

/// <summary>Zero-dependency bounded TTL cache.</summary>
public sealed class DjongCache
{
    private readonly ConcurrentDictionary<string, (object? Value, DateTimeOffset Expires)> _store = new();

    /// <summary>Stores a value under <paramref name="key"/> with an optional time-to-live (defaults to 60 seconds).</summary>
    public void Set(string key, object? value, TimeSpan? ttl = null) =>
        _store[key] = (value, DateTimeOffset.UtcNow + (ttl ?? TimeSpan.FromSeconds(60)));

    /// <summary>Returns the cached value if present and not expired; otherwise returns the default value of <typeparamref name="T"/>.</summary>
    public T? Get<T>(string key)
    {
        if (!_store.TryGetValue(key, out var entry)) return default;
        if (DateTimeOffset.UtcNow >= entry.Expires) { _store.TryRemove(key, out _); return default; }
        return entry.Value is T typed ? typed : default;
    }

    /// <summary>Removes a cached entry by key.</summary>
    public bool Remove(string key) => _store.TryRemove(key, out _);

    /// <summary>Clears all cached entries.</summary>
    public void Clear() => _store.Clear();
}

/// <summary>Zero-dependency multi-locale i18n translator.</summary>
public sealed class DjongI18n
{
    private readonly string _defaultLocale;
    private readonly Dictionary<string, Dictionary<string, string>> _messages = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Creates a translator with the given fallback locale.</summary>
    public DjongI18n(string defaultLocale = "en") => _defaultLocale = defaultLocale;

    /// <summary>Registers or merges translation keys for a locale.</summary>
    public void Add(string locale, Dictionary<string, string> catalog)
    {
        if (!_messages.TryGetValue(locale, out var map)) _messages[locale] = map = new();
        foreach (var kv in catalog) map[kv.Key] = kv.Value;
    }

    /// <summary>Translates a key for the requested locale (falling back to the default locale or the key itself) with optional <c>{var}</c> interpolation.</summary>
    public string T(string key, string? locale = null, Dictionary<string, object?>? vars = null)
    {
        var loc = locale ?? _defaultLocale;
        string? tpl = null;
        if (_messages.TryGetValue(loc, out var m)) m.TryGetValue(key, out tpl);
        if (tpl is null && _messages.TryGetValue(_defaultLocale, out var d)) d.TryGetValue(key, out tpl);
        var result = tpl ?? key;
        if (vars is not null)
        {
            foreach (var kv in vars) result = result.Replace("{" + kv.Key + "}", kv.Value?.ToString() ?? "");
        }
        return result;
    }
}
