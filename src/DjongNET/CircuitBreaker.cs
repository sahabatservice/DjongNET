namespace DjongNET;

/// <summary>Operational state of a <see cref="CircuitBreaker"/>.</summary>
public enum CircuitState
{
    /// <summary>Normal operation; requests flow through.</summary>
    CLOSED,
    /// <summary>Tripped state; requests fail fast with <see cref="CircuitOpenException"/>.</summary>
    OPEN,
    /// <summary>Probe state after cooldown; limited calls are allowed to verify recovery.</summary>
    HALF_OPEN
}

/// <summary>Exception thrown when a call is rejected because the circuit breaker is <see cref="CircuitState.OPEN"/>.</summary>
public sealed class CircuitOpenException : Exception
{
    /// <summary>Creates a new <see cref="CircuitOpenException"/>.</summary>
    public CircuitOpenException(string message = "Circuit breaker is OPEN") : base(message) { }
}

/// <summary>Zero-dependency <c>CLOSED</c>/<c>OPEN</c>/<c>HALF_OPEN</c> circuit breaker for resilient outbound calls.</summary>
public sealed class CircuitBreaker
{
    private readonly object _gate = new();
    private readonly int _failureThreshold;
    private readonly TimeSpan _resetTimeout;
    private readonly int _halfOpenMaxSuccesses;
    private readonly Func<DateTimeOffset> _clock;

    private CircuitState _state = CircuitState.CLOSED;
    private int _failureCount;
    private int _halfOpenSuccesses;
    private DateTimeOffset _openedAt;

    /// <summary>Creates a new circuit breaker.</summary>
    /// <param name="failureThreshold">Consecutive failures required to open the circuit.</param>
    /// <param name="resetTimeout">Cooldown duration before transitioning from <see cref="CircuitState.OPEN"/> to <see cref="CircuitState.HALF_OPEN"/>.</param>
    /// <param name="halfOpenMaxSuccesses">Consecutive successes in <see cref="CircuitState.HALF_OPEN"/> required to close the circuit.</param>
    /// <param name="clock">Optional clock delegate for deterministic testing.</param>
    public CircuitBreaker(
        int failureThreshold = 5,
        TimeSpan? resetTimeout = null,
        int halfOpenMaxSuccesses = 1,
        Func<DateTimeOffset>? clock = null)
    {
        if (failureThreshold < 1) throw new ArgumentOutOfRangeException(nameof(failureThreshold));
        if (halfOpenMaxSuccesses < 1) throw new ArgumentOutOfRangeException(nameof(halfOpenMaxSuccesses));

        _failureThreshold = failureThreshold;
        _resetTimeout = resetTimeout ?? TimeSpan.FromSeconds(30);
        _halfOpenMaxSuccesses = halfOpenMaxSuccesses;
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    /// <summary>Current effective state of the circuit breaker.</summary>
    public CircuitState State
    {
        get
        {
            lock (_gate)
            {
                RefreshStateLocked();
                return _state;
            }
        }
    }

    /// <summary>Current consecutive failure count.</summary>
    public int FailureCount
    {
        get
        {
            lock (_gate) return _failureCount;
        }
    }

    /// <summary>Executes a synchronous operation guarded by the circuit breaker.</summary>
    public T Execute<T>(Func<T> fn)
    {
        ArgumentNullException.ThrowIfNull(fn);
        BeforeCall();
        try
        {
            var result = fn();
            OnSuccess();
            return result;
        }
        catch
        {
            OnFailure();
            throw;
        }
    }

    /// <summary>Executes an asynchronous operation guarded by the circuit breaker.</summary>
    public async Task<T> ExecuteAsync<T>(Func<Task<T>> fn)
    {
        ArgumentNullException.ThrowIfNull(fn);
        BeforeCall();
        try
        {
            var result = await fn();
            OnSuccess();
            return result;
        }
        catch
        {
            OnFailure();
            throw;
        }
    }

    /// <summary>Manually resets the circuit breaker back to <see cref="CircuitState.CLOSED"/>.</summary>
    public void Reset()
    {
        lock (_gate)
        {
            _state = CircuitState.CLOSED;
            _failureCount = 0;
            _halfOpenSuccesses = 0;
        }
    }

    /// <summary>Checks circuit state before executing an operation and throws <see cref="CircuitOpenException"/> when open.</summary>
    private void BeforeCall()
    {
        lock (_gate)
        {
            RefreshStateLocked();
            if (_state == CircuitState.OPEN)
                throw new CircuitOpenException();
        }
    }

    /// <summary>Transitions an open circuit to half-open once the reset timeout has elapsed. Caller must hold <c>_gate</c>.</summary>
    private void RefreshStateLocked()
    {
        if (_state == CircuitState.OPEN && _clock() - _openedAt >= _resetTimeout)
        {
            _state = CircuitState.HALF_OPEN;
            _halfOpenSuccesses = 0;
        }
    }

    /// <summary>Records a successful call and closes a half-open circuit after enough consecutive successes.</summary>
    private void OnSuccess()
    {
        lock (_gate)
        {
            if (_state == CircuitState.HALF_OPEN)
            {
                _halfOpenSuccesses++;
                if (_halfOpenSuccesses >= _halfOpenMaxSuccesses)
                {
                    _state = CircuitState.CLOSED;
                    _failureCount = 0;
                    _halfOpenSuccesses = 0;
                }
            }
            else
            {
                _failureCount = 0;
            }
        }
    }

    /// <summary>Records a failed call and opens the circuit when the failure threshold is reached or a half-open probe fails.</summary>
    private void OnFailure()
    {
        lock (_gate)
        {
            _failureCount++;
            if (_state == CircuitState.HALF_OPEN || _failureCount >= _failureThreshold)
            {
                _state = CircuitState.OPEN;
                _openedAt = _clock();
                _halfOpenSuccesses = 0;
            }
        }
    }
}
