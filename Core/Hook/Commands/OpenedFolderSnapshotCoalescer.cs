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
    private int _inFlight;
    private int _pending;

    public OpenedFolderSnapshotCoalescer(Action publish, Action<Exception> onError)
    {
        _publish = publish;
        _onError = onError;
    }

    public void Request()
    {
        if (Interlocked.CompareExchange(ref _inFlight, 1, 0) != 0)
        {
            // A build is already running; remember that its result will be stale and rerun once it ends.
            Interlocked.Exchange(ref _pending, 1);
            return;
        }

        _ = Task.Run(Run);
    }

    private void Run()
    {
        while (true)
        {
            Interlocked.Exchange(ref _pending, 0);
            try
            {
                _publish();
            }
            catch (Exception ex)
            {
                _onError(ex);
            }

            // Release the gate before checking for requests that arrived during the build: a request
            // landing after this point can take the gate itself and start a fresh build.
            Interlocked.Exchange(ref _inFlight, 0);
            if (Interlocked.Exchange(ref _pending, 0) == 0) return;
            if (Interlocked.CompareExchange(ref _inFlight, 1, 0) != 0) return;
        }
    }
}
