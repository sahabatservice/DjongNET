using System.Text.Json.Nodes;

namespace DjongNET;

/// <summary>A unit of background work held by <see cref="DjongJobs"/>.</summary>
public sealed class DjongJob
{
    /// <summary>Unique, monotonically increasing job identifier.</summary>
    public long Id { get; init; }

    /// <summary>Registered handler name.</summary>
    public string Name { get; init; } = "";

    /// <summary>Arbitrary JSON payload handed to the handler.</summary>
    public JsonNode? Payload { get; init; }

    /// <summary>Higher numbers run first; equal priorities run in FIFO order.</summary>
    public int Priority { get; init; }

    /// <summary>Maximum number of retries after the first failed attempt.</summary>
    public int MaxRetries { get; init; }

    /// <summary>Number of attempts already made.</summary>
    public int Attempts { get; set; }

    /// <summary>Message of the last error, if any.</summary>
    public string? LastError { get; set; }
}

/// <summary>Zero-dependency in-process job queue with priority ordering, retries and a dead letter queue (DLQ).</summary>
public sealed class DjongJobs
{
    private readonly object _gate = new();
    private readonly Dictionary<string, Func<JsonNode?, Task>> _handlers = new();
    private readonly List<DjongJob> _queue = [];
    private readonly List<DjongJob> _dead = [];
    private long _nextId;

    /// <summary>Registers (or replaces) the handler for a job name.</summary>
    public DjongJobs Register(string name, Func<JsonNode?, Task> handler)
    {
        lock (_gate) _handlers[name] = handler;
        return this;
    }

    /// <summary>Registers a synchronous handler for a job name.</summary>
    public DjongJobs Register(string name, Action<JsonNode?> handler) =>
        Register(name, payload => { handler(payload); return Task.CompletedTask; });

    /// <summary>Enqueues a job and returns its id.</summary>
    /// <param name="name">Registered handler name.</param>
    /// <param name="payload">JSON payload for the handler.</param>
    /// <param name="priority">Higher priority runs first.</param>
    /// <param name="maxRetries">Retries allowed after the first failure before the job lands in the DLQ.</param>
    public long Enqueue(string name, JsonNode? payload = null, int priority = 0, int maxRetries = 3)
    {
        lock (_gate)
        {
            var job = new DjongJob { Id = ++_nextId, Name = name, Payload = payload, Priority = priority, MaxRetries = maxRetries };
            _queue.Add(job);
            return job.Id;
        }
    }

    /// <summary>Number of jobs waiting to run.</summary>
    public int Pending { get { lock (_gate) return _queue.Count; } }

    /// <summary>Snapshot of the dead letter queue.</summary>
    public IReadOnlyList<DjongJob> DeadLetters { get { lock (_gate) return _dead.ToList(); } }

    /// <summary>Moves a dead job back to the queue with a fresh attempt counter. Returns false when the id is unknown.</summary>
    public bool Requeue(long id)
    {
        lock (_gate)
        {
            var job = _dead.FirstOrDefault(j => j.Id == id);
            if (job is null) return false;
            _dead.Remove(job);
            job.Attempts = 0;
            _queue.Add(job);
            return true;
        }
    }

    /// <summary>Dequeues the highest-priority pending job (FIFO on ties), or <see langword="null"/> when empty.</summary>
    private DjongJob? TakeNext()
    {
        lock (_gate)
        {
            if (_queue.Count == 0) return null;
            // Highest priority first; the lowest id wins ties so ordering stays FIFO.
            var next = _queue.OrderByDescending(j => j.Priority).ThenBy(j => j.Id).First();
            _queue.Remove(next);
            return next;
        }
    }

    /// <summary>Runs queued jobs until the queue is empty (failed jobs are retried in place). Returns the number of successful runs.</summary>
    public async Task<int> RunPendingAsync()
    {
        var succeeded = 0;
        while (TakeNext() is { } job)
        {
            Func<JsonNode?, Task>? handler;
            lock (_gate) _handlers.TryGetValue(job.Name, out handler);
            job.Attempts++;
            try
            {
                if (handler is null) throw new InvalidOperationException($"No handler registered for job '{job.Name}'");
                await handler(job.Payload);
                succeeded++;
            }
            catch (Exception ex)
            {
                job.LastError = ex.Message;
                lock (_gate)
                {
                    // Attempts includes the first run, so retries used = Attempts - 1.
                    if (job.Attempts - 1 < job.MaxRetries) _queue.Add(job);
                    else _dead.Add(job);
                }
            }
        }
        return succeeded;
    }
}
