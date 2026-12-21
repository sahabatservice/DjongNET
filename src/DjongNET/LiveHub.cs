using System.Text;
using System.Text.Json;

namespace DjongNET;

/// <summary>Zero-dependency Server-Sent Events (SSE) publish/subscribe hub.</summary>
public sealed class LiveHub
{
    private readonly object _gate = new();
    private readonly Dictionary<string, List<Action<string>>> _channels = new(StringComparer.Ordinal);
    private readonly Queue<(string Channel, string Frame)> _history = new();
    private readonly int _maxHistory;

    /// <summary>Creates a new SSE hub with an optional bounded history buffer.</summary>
    /// <param name="maxHistory">Maximum number of recent formatted SSE frames retained for replay.</param>
    public LiveHub(int maxHistory = 50)
    {
        _maxHistory = Math.Max(0, maxHistory);
    }

    /// <summary>Formats an SSE event frame (<c>event:</c> and <c>data:</c> lines terminated by a blank line).</summary>
    /// <param name="eventName">Event name emitted in the <c>event:</c> field.</param>
    /// <param name="data">Payload object (serialized as JSON unless already a string).</param>
    /// <param name="id">Optional event identifier emitted in the <c>id:</c> field.</param>
    public static string FormatEvent(string eventName, object? data, string? id = null)
    {
        var sb = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(id))
            sb.Append("id: ").Append(id.Replace("\r", "").Replace("\n", "")).Append('\n');

        if (!string.IsNullOrWhiteSpace(eventName))
            sb.Append("event: ").Append(eventName.Replace("\r", "").Replace("\n", "")).Append('\n');

        var payload = data switch
        {
            null => "null",
            string s => s,
            _ => JsonSerializer.Serialize(data)
        };

        var lines = payload.Replace("\r\n", "\n").Split('\n');
        foreach (var line in lines)
            sb.Append("data: ").Append(line).Append('\n');

        sb.Append('\n');
        return sb.ToString();
    }

    /// <summary>Subscribes a listener to the wildcard (<c>*</c>) channel and returns an unsubscribe delegate.</summary>
    public Action Subscribe(Action<string> listener) => Subscribe("*", listener);

    /// <summary>Subscribes a listener to a specific channel (or <c>*</c> for all events) and returns an unsubscribe delegate.</summary>
    public Action Subscribe(string channel, Action<string> listener)
    {
        ArgumentNullException.ThrowIfNull(listener);
        var key = string.IsNullOrWhiteSpace(channel) ? "*" : channel;

        lock (_gate)
        {
            if (!_channels.TryGetValue(key, out var list))
            {
                list = [];
                _channels[key] = list;
            }
            list.Add(listener);
        }

        return () =>
        {
            lock (_gate)
            {
                if (_channels.TryGetValue(key, out var list))
                {
                    list.Remove(listener);
                    if (list.Count == 0) _channels.Remove(key);
                }
            }
        };
    }

    /// <summary>Publishes an SSE event to subscribers on <paramref name="channel"/> and wildcard (<c>*</c>) listeners.</summary>
    /// <returns>The number of listeners notified.</returns>
    public int Publish(string eventName, object? data = null, string channel = "*", string? id = null)
    {
        var key = string.IsNullOrWhiteSpace(channel) ? "*" : channel;
        var frame = FormatEvent(eventName, data, id);
        List<Action<string>> targets = [];

        lock (_gate)
        {
            if (_maxHistory > 0)
            {
                _history.Enqueue((key, frame));
                while (_history.Count > _maxHistory) _history.Dequeue();
            }

            if (_channels.TryGetValue(key, out var exact))
                targets.AddRange(exact);

            if (key != "*" && _channels.TryGetValue("*", out var wildcard))
                targets.AddRange(wildcard);
        }

        foreach (var listener in targets)
            listener(frame);

        return targets.Count;
    }

    /// <summary>Total number of active subscriber registrations across all channels.</summary>
    public int SubscriberCount
    {
        get
        {
            lock (_gate)
            {
                var total = 0;
                foreach (var list in _channels.Values) total += list.Count;
                return total;
            }
        }
    }

    /// <summary>Returns recently published SSE frames, optionally filtered by channel.</summary>
    public IReadOnlyList<string> GetRecentFrames(string? channel = null)
    {
        lock (_gate)
        {
            if (string.IsNullOrWhiteSpace(channel) || channel == "*")
                return _history.Select(h => h.Frame).ToList();

            return _history.Where(h => h.Channel == channel || h.Channel == "*").Select(h => h.Frame).ToList();
        }
    }
}
