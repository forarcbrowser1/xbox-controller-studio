namespace XboxControllerStudio.Core;

public sealed class DiagnosticsTracker
{
    private readonly object _sync = new();
    private readonly Queue<DiagnosticEvent> _events = new();
    private readonly int _capacity;
    private readonly ITimeProvider _time;

    private long _xinputCalls;
    private long _sendInputCalls;
    private long _disconnectCount;
    private string? _lastError;
    private double _pollingHz;

    public DiagnosticsTracker(int capacity = 200, ITimeProvider? time = null)
    {
        _capacity = Math.Max(10, capacity);
        _time = time ?? SystemTimeProvider.Instance;
    }

    public event Action<DiagnosticEvent>? EventRecorded;

    public void Record(string category, string message)
    {
        var evt = new DiagnosticEvent(_time.UtcNow, category, message);
        lock (_sync)
        {
            if (_events.Count >= _capacity)
            {
                _events.Dequeue();
            }

            _events.Enqueue(evt);
            if (string.Equals(category, "Error", StringComparison.OrdinalIgnoreCase))
            {
                _lastError = message;
            }
        }

        EventRecorded?.Invoke(evt);
    }

    public void IncrementXInputCalls() => Interlocked.Increment(ref _xinputCalls);

    public void IncrementSendInputCalls(long count = 1) => Interlocked.Add(ref _sendInputCalls, count);

    public void IncrementDisconnectCount() => Interlocked.Increment(ref _disconnectCount);

    public void SetLastError(string? message)
    {
        lock (_sync)
        {
            _lastError = message;
        }
    }

    public void SetPollingHz(double hz)
    {
        lock (_sync)
        {
            _pollingHz = hz;
        }
    }

    public void ClearEvents()
    {
        lock (_sync)
        {
            _events.Clear();
            _lastError = null;
        }
    }

    public DiagnosticsSnapshot Snapshot()
    {
        lock (_sync)
        {
            return new DiagnosticsSnapshot(
                _events.ToArray(),
                Interlocked.Read(ref _xinputCalls),
                Interlocked.Read(ref _sendInputCalls),
                Interlocked.Read(ref _disconnectCount),
                _lastError,
                _pollingHz);
        }
    }
}
