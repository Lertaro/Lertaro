using System.Diagnostics;
using System.IO.Pipes;
using Lertaro.Core.Services.Search;
using Lertaro.Core.Wire;
using Lertaro.Core.Hook.Commands;
namespace Lertaro.Core.Hook.Ipc;

public sealed class HookIpcClient : IDisposable
{
    private Process? _hookProcess;
    private readonly HookLaunchBroker _launchBroker = new();
    private NamedPipeClientStream? _eventPipe;
    private NamedPipeClientStream? _cmdPipe;
    private CancellationTokenSource? _cts;
    private Task? _listenTask;
    private Task? _stopTask;
    private readonly object _lifecycleGate = new();
    private int _stopping;
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private const int LaunchRetryDelayFirstMs = 5_000, LaunchRetryDelayMaxMs = 60_000;
    private int _launchRetryDelayMs = LaunchRetryDelayFirstMs;
    public int ServiceProcessId { get; private set; }
    // False during cold-start or hook downtime, so IPC-bound calls fail fast instead of waiting for an unreachable reply.
    public bool IsConnected => _cmdPipe != null && _cmdPipe.IsConnected;
    private bool _isHotkeysDisabled;

    public bool IsHotkeysDisabled
    {
        get => _isHotkeysDisabled;

        set
        {
            if (_isHotkeysDisabled != value)
            {
                _isHotkeysDisabled = value;
                SendMessage(new IpcMessage { Id = IpcMessageId.SetHotkeysDisabled, BoolVal = value });
            }
        }
    }

    /// <summary>Asks the hook to put its low-level hooks back up. Windows drops them silently once a
    /// callback overruns the hook timeout -- which resume is prone to -- and the handle it returned stays
    /// valid, so only a caller outside that process can notice. See <see cref="IpcMessageId.RearmHooks"/>.</summary>
    public void RearmHooks() => SendMessage(new IpcMessage { Id = IpcMessageId.RearmHooks });

    /// <summary>
    /// Ends this round with the hook so the retry loop asks for another one, with whatever the settings now
    /// say about elevation. The hook is told to exit rather than killed -- the same message a shutdown sends
    /// -- and the receive loop notices the exit by itself, so this needs no lifecycle plumbing of its own and
    /// does not stop the client.
    /// </summary>
    public void RelaunchHook() => SendMessage(new IpcMessage { Id = IpcMessageId.Stop });

    private async Task ClosePipesAsync()
    {
        try
        {
            await _writeGate.WaitAsync().ConfigureAwait(false);
            try
            {
                _eventPipe?.Dispose(); _eventPipe = null;
                _cmdPipe?.Dispose(); _cmdPipe = null;
            }
            finally { _writeGate.Release(); }
        }
        catch (ObjectDisposedException) { }
    }

    public event Action? OnActivated;
    public event Action? OnQuickPanelHotkey;
    public event Action? OnQuickNavigationHotkey;
    public event Action<char>? OnCharacterTyped;
    public event Action? OnBackspacePressed;
    public event Action? OnEscapePressed;
    public event Action? OnEnterPressed;
    public event Action? OnUpPressed;
    public event Action? OnDownPressed;
    public event Action? OnLeftPressed;
    public event Action? OnRightPressed;
    public event Action<int>? OnCtrlNumberPressed;
    public event Action<int, int>? OnMouseClick;
    public event Action<int, int, IntPtr>? OnMouseDoubleClick;
    public event Action<int, int>? OnMouseMiddleClick;
    public event Action<IntPtr, string, string, bool>? OnExplorerActivated;
    public event Action? OnExplorerDeactivated;
    public event Action<string, bool, bool>? OnPathCaptured;
    public event Action<IReadOnlyList<string>, IReadOnlyList<long>>? OnOpenedFoldersCaptured;
    public event Action? OnActiveWindowMoved;
    public event Action<string>? OnError;
    public HookIpcClient() { }

    public void Start()
    {
        lock (_lifecycleGate)
        {
            if (_cts != null || _stopping != 0) return;
            var cts = _cts = new CancellationTokenSource();
            _listenTask = Task.Run(() => RunLoop(cts.Token));
        }
    }
    public void Stop() => _ = StopAsync();

    public Task StopAsync()
    {
        lock (_lifecycleGate)
            return _stopTask ??= StopCoreAsync();
    }

    private async Task StopCoreAsync()
    {
        Interlocked.Exchange(ref _stopping, 1);
        // Keep the receive loop alive until Stop has been written; its finally disposes both pipes.
        await SendMessageAsync(new IpcMessage { Id = IpcMessageId.Stop }).ConfigureAwait(false);
        _cts?.Cancel();
        await ClosePipesAsync().ConfigureAwait(false);
        if (_listenTask != null)
        {
            try { await _listenTask.ConfigureAwait(false); }
            catch (OperationCanceledException) { }
        }
    }
    public void SendMessage(IpcMessage msg) => _ = SendMessageAsync(msg);

    /// <summary>
    /// Sends a command and reports whether the write actually reached the hook. That is all either side can
    /// know of a fire-and-forget command -- there is no reply channel -- but it is enough to tell "the hook
    /// was told" from "the command never left this process", which is the difference a user-facing action
    /// needs before it claims success.
    /// </summary>
    public Task<bool> TrySendMessageAsync(IpcMessage msg) => SendMessageAsync(msg);

    /// <summary>
    /// Commands that leave a state the hook keeps applying until it is told otherwise. Losing one is not
    /// "a dropped write": the hook carries the previous value, and for the inline-visibility flags that
    /// value is what stops Escape, Backspace and the arrows reaching the foreground application. They are
    /// remembered and re-sent after every successful connect, which is what the hotkey-disabled flag
    /// already did by hand.
    /// </summary>
    private static readonly HashSet<IpcMessageId> StickyStates =
    [
        IpcMessageId.SetAppProcessId,
        IpcMessageId.SetHotkeysDisabled,
        IpcMessageId.SetQuickSearchVisible,
        IpcMessageId.SetInlineSearchVisible,
        IpcMessageId.SetInlineWindowOnScreen,
    ];

    private readonly Dictionary<IpcMessageId, IpcMessage> _pendingState = new();

    private async Task<bool> SendMessageAsync(IpcMessage msg)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        // False until a write is confirmed, so a pipe that died mid-write still reports not sent.
        var sent = false;
        try
        {
            await _writeGate.WaitAsync(timeout.Token).ConfigureAwait(false);

            try
            {
                if (_cmdPipe is { IsConnected: true } cmdPipe)
                {
                    await PipeRequestBinarySerializer.WriteMessageAsync(cmdPipe, msg, timeout.Token).ConfigureAwait(false);
                    sent = true;
                }

                if (StickyStates.Contains(msg.Id))
                {
                    _pendingState[msg.Id] = msg;
                    if (!sent)
                        Logger.Log($"[HookIpcClient] {msg.Id} could not reach the hook; re-sent on connect.", LogLevel.Debug);
                }
                else if (!sent)
                {
                    // Warn, not Debug: this drops a command the user just asked for (a dialog navigation, a
                    // focus hand-off) with no reply channel to report it, so the line is the only evidence
                    // that it never left this process.
                    Logger.Log($"[HookIpcClient] Dropped {msg.Id}: the hook pipe is not connected.", LogLevel.Warn);
                }
            }

            finally
            {
                _writeGate.Release();
            }
        }

        catch (Exception ex)
        {
            Logger.Log($"[HookIpcClient] Failed to send IPC message {msg.Id}: {ex.Message}", LogLevel.Warn);
        }

        return sent;
    }

    /// <summary>
    /// Replays the remembered state onto a freshly connected hook, so a command lost during the
    /// reconnect window cannot leave the new connection carrying a stale view of the App's windows.
    /// Caller holds <see cref="_writeGate"/>.
    /// </summary>
    private async Task ResendPendingStateAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        foreach (var state in _pendingState.Values.ToList())
        {
            if (_cmdPipe is not { IsConnected: true })
                return;

            await PipeRequestBinarySerializer.WriteMessageAsync(_cmdPipe, state, timeout.Token).ConfigureAwait(false);
        }
    }
    private async Task RunLoop(CancellationToken token)
    {
        while (!token.IsCancellationRequested && Volatile.Read(ref _stopping) == 0)
        {
            try
            {
                _hookProcess = await LaunchHookProcessAsync(token).ConfigureAwait(false);
                if (_hookProcess == null)
                {
                    // Warn, not Error: expected on a cold start while the Service is still coming up --
                    // this loop retries and self-heals once it's reachable. Inside the
                    // cold-start window it is Debug outright so a boot does not log a batch of these.
                    var level = ServicePipeReadinessGate.Instance.IsColdStart(Environment.TickCount64)
                        ? LogLevel.Debug
                        : LogLevel.Warn;
                    Logger.Log("[HookIpcClient] Failed to launch hook process.", level);
                    // Back off to a minute instead of retrying on a fixed 5s beat forever. A service that is
                    // merely still starting heals inside the first few rounds; a launch that can never succeed
                    // (the pipe object sits above this process's reach, a broken install) would otherwise write
                    // the same two lines twelve times a minute for the whole session, as issue #342's logs did.
                    await Task.Delay(_launchRetryDelayMs, token);
                    _launchRetryDelayMs = Math.Min(_launchRetryDelayMs * 2, LaunchRetryDelayMaxMs);
                    continue;
                }
                _launchRetryDelayMs = LaunchRetryDelayFirstMs;

                ServiceProcessId = _hookProcess.Id;
                Logger.Log($"[HookIpcClient] Hook process launched (PID {_hookProcess.Id}), connecting to Event and Cmd pipes...", LogLevel.Debug);
                await Task.Delay(500, token);
                using var eventPipe = new NamedPipeClientStream(".", HookIpcNames.EventPipeName, PipeDirection.In, PipeOptions.Asynchronous);
                using var cmdPipe = new NamedPipeClientStream(".", HookIpcNames.CmdPipeName, PipeDirection.Out, PipeOptions.Asynchronous);

                await Task.WhenAll(

                    eventPipe.ConnectAsync(5000, token),
                    cmdPipe.ConnectAsync(5000, token)

                ).ConfigureAwait(false);
                Logger.Log("[HookIpcClient] Connected to hook pipes.", LogLevel.Debug);

                // Connected is not the same as connected to *our* hook: the pipe name is derived from the
                // user's identity and session rather than being secret, so a process that answered the
                // name first would otherwise go on driving this app's Explorer/inline-search state and
                // hand it tool-run requests to execute.
                var serverPid = HookPipePeer.TryGetServerProcessId(eventPipe);
                if (HookPipePeer.IsImpersonation(serverPid, _hookProcess.Id))
                {
                    throw new UnauthorizedAccessException(
                        $"Hook pipe is served by PID {serverPid}, expected {_hookProcess.Id}.");
                }

                // Only now do the streams become the ones SendMessageAsync writes to. Publishing them
                // before ConnectAsync -- as this used to -- let IsConnected be consulted on pipes that
                // were not connected yet, which is how a state command sent in that window disappeared
                // without a word.
                await _writeGate.WaitAsync(token).ConfigureAwait(false);
                try
                {
                    _eventPipe = eventPipe;
                    _cmdPipe = cmdPipe;
                    await ResendPendingStateAsync().ConfigureAwait(false);
                }

                finally
                {
                    _writeGate.Release();
                }

                // Send initial process ID of the App so the Hook can ignore it.
                SendMessage(new IpcMessage { Id = IpcMessageId.SetAppProcessId, ProcessId = (uint)Environment.ProcessId });
                SendMessage(new IpcMessage { Id = IpcMessageId.SetHotkeysDisabled, BoolVal = _isHotkeysDisabled });
                // Listen for events from Hook Service.
                while (!token.IsCancellationRequested && eventPipe.IsConnected && !_hookProcess.HasExited)
                {
                    var msg = await PipeRequestBinarySerializer.ReadMessageAsync(eventPipe, token).ConfigureAwait(false);
                    DispatchEvent(msg);
                }
            }

            catch (OperationCanceledException)
            {
                break;
            }

            catch (TimeoutException)
            {
                Logger.Log("[HookIpcClient] Timeout connecting to hook pipe; will retry.", LogLevel.Warn);
            }

            catch (EndOfStreamException)
            {
                Logger.Log("[HookIpcClient] Hook process disconnected (EOF); will restart.", LogLevel.Warn);
            }

            catch (IOException ex)
            {
                Logger.Log($"[HookIpcClient] Pipe IO error: {ex.Message}; will restart.", LogLevel.Warn);
            }

            catch (UnauthorizedAccessException ex)
            {
                // Not a transient fault to retry quietly: a process other than the hook we launched owns
                // the pipe name. Logged at Error so it is visible, and the finally below tears the
                // attempt down so the loop can race for the name again with a genuine hook. The
                // impostor itself is another process's to terminate, not ours.
                Logger.Log($"[HookIpcClient] {ex.Message} Relaunching the hook.", LogLevel.Error);
            }

            catch (Exception ex)
            {
                Logger.Log($"[HookIpcClient] Unexpected error: {ex.Message}; will restart.", LogLevel.Warn);
            }

            finally
            {
                await _writeGate.WaitAsync().ConfigureAwait(false);

                try
                {
                    _eventPipe = null;
                    _cmdPipe = null;
                }

                finally
                {
                    _writeGate.Release();
                }

                try { _hookProcess?.Kill(); } catch { }
                _hookProcess?.Dispose();
                _hookProcess = null;
            }

            if (!token.IsCancellationRequested)
            {
                await Task.Delay(2000, token).ConfigureAwait(false);
            }
        }

        Logger.Log("[HookIpcClient] Loop exited.", LogLevel.Debug);
    }

    private void DispatchEvent(IpcMessage msg)
    {
        try
        {
            switch (msg.Id)
            {
                case IpcMessageId.Activate: OnActivated?.Invoke(); break;
                case IpcMessageId.QuickPanelHotkey: OnQuickPanelHotkey?.Invoke(); break;
                case IpcMessageId.QuickNavigationHotkey: OnQuickNavigationHotkey?.Invoke(); break;
                case IpcMessageId.KeyBackspace: OnBackspacePressed?.Invoke(); break;
                case IpcMessageId.KeyEscape: OnEscapePressed?.Invoke(); break;
                case IpcMessageId.KeyEnter: OnEnterPressed?.Invoke(); break;
                case IpcMessageId.KeyUp: OnUpPressed?.Invoke(); break;
                case IpcMessageId.KeyDown: OnDownPressed?.Invoke(); break;
                case IpcMessageId.KeyLeft: OnLeftPressed?.Invoke(); break;
                case IpcMessageId.KeyRight: OnRightPressed?.Invoke(); break;
                case IpcMessageId.ExplorerDeactivated: OnExplorerDeactivated?.Invoke(); break;
                case IpcMessageId.ActiveWindowMoved: OnActiveWindowMoved?.Invoke(); break;
                case IpcMessageId.KeyChar:
                    OnCharacterTyped?.Invoke(msg.CharVal);
                    break;
                case IpcMessageId.KeyCtrlNumber:
                    OnCtrlNumberPressed?.Invoke(msg.IntVal);
                    break;
                case IpcMessageId.MouseClick:
                    OnMouseClick?.Invoke(msg.MouseX, msg.MouseY);
                    break;
                case IpcMessageId.MouseDoubleClick:
                    OnMouseDoubleClick?.Invoke(msg.MouseX, msg.MouseY, (IntPtr)msg.Hwnd);
                    break;

                case IpcMessageId.MouseMiddleClick:
                    OnMouseMiddleClick?.Invoke(msg.MouseX, msg.MouseY);
                    break;

                case IpcMessageId.ExplorerActivated:
                    OnExplorerActivated?.Invoke(new IntPtr(msg.Hwnd), msg.StringVal1 ?? string.Empty, msg.StringVal2 ?? string.Empty, msg.IsDesktop);
                    break;

                case IpcMessageId.PathCaptured:
                    OnPathCaptured?.Invoke(msg.StringVal1 ?? string.Empty, msg.IsDesktop, msg.IsDialog);
                    break;

                case IpcMessageId.OpenedFoldersCaptured:
                    OnOpenedFoldersCaptured?.Invoke(
                        msg.StringList ?? Array.Empty<string>(),
                        msg.HwndList ?? Array.Empty<long>());
                    break;

                case IpcMessageId.Error:
                    OnError?.Invoke(msg.StringVal1 ?? string.Empty);
                    break;

                case IpcMessageId.ExecuteInlineItemResponse:
                    InlineAdapterIpcCoordinator.SetExecuteItemResult(msg.IntVal, msg.BoolVal);
                    break;

                case IpcMessageId.RunTool:
                    // Off this thread: the tool is a separate process and the App must keep answering
                    // pings while it runs, exactly like the Hook's own snapshot build.
                    _ = Task.Run(() => AppToolRunner.Run(msg.StringVal1 ?? string.Empty, msg.StringVal2 ?? string.Empty, SendMessage));
                    break;
            }
        }

        catch (Exception ex)
        {
            Logger.Log($"[HookIpcClient] Error dispatching IPC message {msg.Id}: {ex.Message}", LogLevel.Warn);
        }
    }

    // Asks for the elevated hook and falls back to an unelevated one when the session cannot provide it;
    // both requests go through the Service, which decides what this session's token actually allows.
    private Task<Process?> LaunchHookProcessAsync(CancellationToken token) =>
        _launchBroker.LaunchAsync(token);

    public void Dispose()
    {
        Stop();
        // Cancel without Dispose: the receive loop still holds this token and registers on it while
        // unwinding (a disposed CTS throws ObjectDisposedException there; it holds no unmanaged
        // resources, so skipping Dispose is safe).
        _launchBroker.Dispose();
    }
}
