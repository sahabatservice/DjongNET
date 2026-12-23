using System.Text.Json;
using System.Text.Json.Nodes;

namespace DjongNET;

/// <summary>
/// Pluggable database abstraction. The .NET BCL does not ship an SQLite driver (Microsoft.Data.Sqlite is a NuGet package),
/// so DjongNET defines this interface and provides <see cref="DjongDB"/>, an in-memory JSON document store, as the zero-dependency implementation.
/// Applications may implement <see cref="IDjongDb"/> over any driver they choose.
/// </summary>
public interface IDjongDb
{
    /// <summary>Inserts a row and returns it with an auto-assigned numeric <c>id</c>.</summary>
    JsonObject Insert(string table, JsonObject row);

    /// <summary>Gets a row by id, or null.</summary>
    JsonObject? Get(string table, long id);

    /// <summary>Returns all rows whose fields equal every entry in <paramref name="where"/> (all rows when null).</summary>
    List<JsonObject> Find(string table, Dictionary<string, object?>? where = null);

    /// <summary>Merges the patch into the row. Returns false when the id does not exist.</summary>
    bool Update(string table, long id, JsonObject patch);

    /// <summary>Deletes a row. Returns false when the id does not exist.</summary>
    bool Delete(string table, long id);

    /// <summary>Counts rows matching the filter.</summary>
    int Count(string table, Dictionary<string, object?>? where = null);
}

/// <summary>Thread-safe in-memory JSON document store with optional file persistence. Implements <see cref="IDjongDb"/>.</summary>
public sealed class DjongDB : IDjongDb
{
    private readonly object _gate = new();
    private readonly Dictionary<string, List<JsonObject>> _tables = new();
    private readonly Dictionary<string, long> _seq = new();
    private readonly string? _path;

    /// <summary>Creates a store. When <paramref name="path"/> is set, existing data is loaded and <see cref="Save"/> writes there.</summary>
    public DjongDB(string? path = null)
    {
        _path = path;
        if (path is not null && File.Exists(path)) Load(path);
    }

    /// <summary>Returns the backing row list for <paramref name="name"/>, creating it if absent.</summary>
    private List<JsonObject> Table(string name)
    {
        if (!_tables.TryGetValue(name, out var t)) _tables[name] = t = [];
        return t;
    }

    /// <summary>Checks whether <paramref name="row"/> matches all key-value equality filters in <paramref name="where"/>.</summary>
    private static bool Matches(JsonObject row, Dictionary<string, object?>? where)
    {
        if (where is null) return true;
        foreach (var kv in where)
        {
            var actual = row[kv.Key];
            var expected = kv.Value is null ? null : JsonValue.Create(JsonSerializer.SerializeToElement(kv.Value));
            if (!JsonNode.DeepEquals(actual, expected)) return false;
        }
        return true;
    }

    /// <inheritdoc />
    public JsonObject Insert(string table, JsonObject row)
    {
        lock (_gate)
        {
            _seq.TryGetValue(table, out var id);
            id++;
            _seq[table] = id;
            var copy = (JsonObject)row.DeepClone();
            copy["id"] = id;
            Table(table).Add(copy);
            return (JsonObject)copy.DeepClone();
        }
    }

    /// <inheritdoc />
    public JsonObject? Get(string table, long id)
    {
        lock (_gate) return (Table(table).FirstOrDefault(r => r["id"]?.GetValue<long>() == id)?.DeepClone()) as JsonObject;
    }

    /// <inheritdoc />
    public List<JsonObject> Find(string table, Dictionary<string, object?>? where = null)
    {
        lock (_gate) return Table(table).Where(r => Matches(r, where)).Select(r => (JsonObject)r.DeepClone()).ToList();
    }

    /// <inheritdoc />
    public bool Update(string table, long id, JsonObject patch)
    {
        lock (_gate)
        {
            var row = Table(table).FirstOrDefault(r => r["id"]?.GetValue<long>() == id);
            if (row is null) return false;
            foreach (var kv in patch)
                if (kv.Key != "id") row[kv.Key] = kv.Value?.DeepClone();
            return true;
        }
    }

    /// <inheritdoc />
    public bool Delete(string table, long id)
    {
        lock (_gate) return Table(table).RemoveAll(r => r["id"]?.GetValue<long>() == id) > 0;
    }

    /// <inheritdoc />
    public int Count(string table, Dictionary<string, object?>? where = null)
    {
        lock (_gate) return Table(table).Count(r => Matches(r, where));
    }

    /// <summary>Persists the store to its file (no-op for purely in-memory stores).</summary>
    public void Save()
    {
        if (_path is null) return;
        lock (_gate)
        {
            var root = new JsonObject();
            foreach (var (name, rows) in _tables)
            {
                var arr = new JsonArray();
                foreach (var r in rows) arr.Add(r.DeepClone());
                root[name] = arr;
            }
            var dir = Path.GetDirectoryName(Path.GetFullPath(_path));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(_path, root.ToJsonString());
        }
    }

    /// <summary>Loads tables and auto-increment sequences from the JSON snapshot at <paramref name="path"/>.</summary>
    private void Load(string path)
    {
        var root = JsonNode.Parse(File.ReadAllText(path)) as JsonObject;
        if (root is null) return;
        foreach (var (name, node) in root)
        {
            var list = Table(name);
            long max = 0;
            foreach (var item in (node as JsonArray) ?? [])
            {
                if (item is not JsonObject o) continue;
                list.Add((JsonObject)o.DeepClone());
                max = Math.Max(max, o["id"]?.GetValue<long>() ?? 0);
            }
            _seq[name] = max;
        }
    }
}
