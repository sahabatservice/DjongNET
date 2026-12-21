namespace DjongNET;

/// <summary>Minimal <c>.env</c> loader: KEY=VALUE lines, comments, optional <c>export</c> prefix and quoted values.</summary>
public sealed class DjongEnv
{
    private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);

    /// <summary>Parses .env text into a new instance.</summary>
    public static DjongEnv Parse(string text)
    {
        var env = new DjongEnv();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            if (line.StartsWith("export ", StringComparison.Ordinal)) line = line[7..].TrimStart();
            var eq = line.IndexOf('=');
            if (eq <= 0) continue;
            var key = line[..eq].Trim();
            var val = line[(eq + 1)..].Trim();
            if (val.Length >= 2 && (val[0] == '"' || val[0] == '\'') && val[^1] == val[0])
            {
                var dq = val[0] == '"';
                val = val[1..^1];
                // Only double quoted values expand escape sequences.
                if (dq) val = val.Replace("\\n", "\n").Replace("\\\"", "\"");
            }
            else
            {
                // Unquoted values may carry a trailing " # comment".
                var hash = val.IndexOf(" #", StringComparison.Ordinal);
                if (hash >= 0) val = val[..hash].TrimEnd();
            }
            env._values[key] = val;
        }
        return env;
    }

    /// <summary>Loads a .env file. A missing file yields an empty instance. When <paramref name="apply"/> is true values are also exported to the process environment without overriding existing variables.</summary>
    public static DjongEnv Load(string path = ".env", bool apply = true)
    {
        var env = File.Exists(path) ? Parse(File.ReadAllText(path)) : new DjongEnv();
        if (apply)
        {
            foreach (var kv in env._values)
                if (Environment.GetEnvironmentVariable(kv.Key) is null) Environment.SetEnvironmentVariable(kv.Key, kv.Value);
        }
        return env;
    }

    /// <summary>Gets a value from the file first, then the process environment, then the fallback.</summary>
    public string? Get(string key, string? fallback = null) =>
        _values.TryGetValue(key, out var v) ? v : Environment.GetEnvironmentVariable(key) ?? fallback;

    /// <summary>Gets an integer value or the fallback when missing or malformed.</summary>
    public int GetInt(string key, int fallback = 0) => int.TryParse(Get(key), out var n) ? n : fallback;

    /// <summary>Gets a boolean value (true, 1, yes, on) or the fallback.</summary>
    public bool GetBool(string key, bool fallback = false) =>
        Get(key) is { } s ? s.ToLowerInvariant() is "true" or "1" or "yes" or "on" : fallback;

    /// <summary>All values parsed from the file.</summary>
    public IReadOnlyDictionary<string, string> Values => _values;
}
