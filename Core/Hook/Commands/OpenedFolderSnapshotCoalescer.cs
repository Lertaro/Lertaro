namespace Lertaro.Core.Hook.Commands;

/// <summary>
/// Runs opened-folder snapshot builds one at a time and coalesces requests that arrive during a build
/// into a single follow-up build. A dropped request left the card with a snapshot it had already asked
/// for and would not ask for again.
/// </summary>
internal sealed class OpenedFolderSnapshotCoalescer
{
    private readonly Action _publish;
    private readonly Action<Exception> _onError;
    private readonly Lock _gate = new();
    private bool _inFlight;
    private bool _pending;

    public OpenedFolderSnapshotCoalescer(Action publish, Action<Exception> onError)
    {
        _publish = publish;
        _onError = onError;
    }

    public void Request()
    {
        lock (_gate)
        {
            if (_inFlight)
            {
                _pending = true;
                return;
            }
            _inFlight = true;
        }

        _ = Task.Run(Run);
    }

    private void Run()
    {
        while (true)
        {
            try
            {
                _publish();
            }
            catch (Exception ex)
            {
                _onError(ex);
            }

            // Decide whether to retire in the same critical section that records a follow-up.
            lock (_gate)
            {
                if (!_pending)
                {
                    _inFlight = false;
                    return;
                }
                _pending = false;
            }
        }
    }
}
