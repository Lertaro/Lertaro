using Lertaro.Core.Wire;
using Lertaro.Core.Hook.Ipc;
namespace Lertaro.Core.Hook.Commands;

public sealed class HookCommandHandler
{
    private readonly HookProcess _process;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] bool fAttach);

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr SetActiveWindow(IntPtr hWnd);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr SetFocus(IntPtr hWnd);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, IntPtr dwExtraInfo);

    private const byte VK_MENU = 0x12;
    private const byte VK_UNASSIGNED = 0xFF;
    private const uint KEYEVENTF_KEYUP = 0x0002;

    public HookCommandHandler(HookProcess process) => _process = process;

    // 0 = idle, 1 = a snapshot is being built. See PublishOpenedFoldersOffThread.
    private int _snapshotInFlight;

    /// <summary>
    /// Builds opened-folder snapshots off the Hook IPC read/accept loops, since external collectors can
    /// take several seconds. Allow only one build in flight and drop overlapping requests: a snapshot is
    /// current state, not an event stream. Share the guard between HandleAppCommand and
    /// HookIpcServer.OnConnected.
    /// </summary>
    internal void PublishOpenedFoldersOffThread()
    {
        if (Interlocked.CompareExchange(ref _snapshotInFlight, 1, 0) != 0)
        {
            Logger.Log("[HookCommandHandler] Opened-folders snapshot already in flight; skipping this request.", LogLevel.Debug);
            return;
        }

        _ = Task.Run(() =>
        {
            try
            {
                _process.PublishOpenedFolders();
            }
            catch (Exception ex)
            {
                Logger.Log($"[HookCommandHandler] Opened-folders snapshot failed: {ex.Message}", LogLevel.Warn);
            }
            finally
            {
                Interlocked.Exchange(ref _snapshotInFlight, 0);
            }
        });
    }

    public void HandleAppCommand(IpcMessage msg)
    {
        try
        {
            switch (msg.Id)
            {
                case IpcMessageId.SetQuickSearchVisible:
                    _process.KeyboardHook?.IsQuickSearchWindowVisible = msg.BoolVal;
                    break;
                case IpcMessageId.SetInlineSearchVisible:
                    _process.KeyboardHook?.IsInlineSearchVisible = msg.BoolVal;
                    break;
                case IpcMessageId.SetInlineWindowOnScreen:
                    _process.KeyboardHook?.IsInlineWindowOnScreen = msg.BoolVal;
                    // Steady demand for the host's path: while the window is up its scope and dock have to
                    // keep following, and a host read is otherwise suppressed as pointer noise.
                    _process.ExplorerTracker?.SetInlineWindowOnScreen(msg.BoolVal);
                    break;
                case IpcMessageId.RequestOpenedFolders:
                    PublishOpenedFoldersOffThread();
                    break;

                case IpcMessageId.ToolResult:
                    // The App ran a tool for us (see HookToolRunRequest for why it has to be the App).
                    // Completing a task is all this does, so it cannot stall the read loop.
                    HookToolRunRequest.Complete(msg);
                    break;
                case IpcMessageId.SetAppProcessId:
                    _process.AppProcessId = msg.ProcessId;
                    _process.KeyboardHook?.AppProcessId = msg.ProcessId;
                    _process.ExplorerTracker?.AppProcessId = msg.ProcessId;
                    break;
                case IpcMessageId.NavigateDialog:
                    FileDialogCommandHandler.HandleNavigateDialog(_process, msg);
                    break;
                case IpcMessageId.RestoreDialogFocus:
                    FileDialogCommandHandler.HandleRestoreDialogFocus(_process, msg);
                    break;

                case IpcMessageId.ForceForeground:
                    {
                        var appHwnd = (IntPtr)msg.Hwnd;
                        if (appHwnd != IntPtr.Zero)
                        {
                            Logger.Log($"[HookCommandHandler] Forcing foreground for HWND 0x{appHwnd.ToInt64():X}", LogLevel.Debug);

                            if (msg.BoolVal)
                            {
                                // Simulate Alt only for callers without recent input on this thread. Quick Navigation already
                                // has a mouse event and skips this tap, which could deactivate its popup.
                                //
                                // keybd_event is asynchronous, so Alt may arrive after SetForegroundWindow. A bare tap would
                                // activate SC_KEYMENU and consume the next typed character. Insert unassigned VK 0xFF between
                                // Alt down/up to mark Alt as used without generating a character.
                                keybd_event(VK_MENU, 0, 0, IntPtr.Zero);
                                keybd_event(VK_UNASSIGNED, 0, 0, IntPtr.Zero);
                                keybd_event(VK_UNASSIGNED, 0, KEYEVENTF_KEYUP, IntPtr.Zero);
                                keybd_event(VK_MENU, 0, KEYEVENTF_KEYUP, IntPtr.Zero);
                            }

                            var fgHwnd = GetForegroundWindow();
                            var fgThreadId = GetWindowThreadProcessId(fgHwnd, out _);
                            var currentThreadId = GetCurrentThreadId();

                            var attached = false;
                            if (fgThreadId != 0 && fgThreadId != currentThreadId)
                            {
                                attached = AttachThreadInput(currentThreadId, fgThreadId, true);
                            }

                            try
                            {
                                SetForegroundWindow(appHwnd);
                                SetActiveWindow(appHwnd);
                                SetFocus(appHwnd);
                            }
                            finally
                            {
                                if (attached)
                                {
                                    AttachThreadInput(currentThreadId, fgThreadId, false);
                                }
                            }
                        }
                    }
                    break;

                case IpcMessageId.ReloadSettings:
                    {
                        var newSettings = UserSettings.ForceReload();
                        if (Enum.TryParse<LogLevel>(newSettings.LogLevel, ignoreCase: true, out var newLogLevel))
                            Logger.MinimumLevel = newLogLevel;
                        _process.KeyboardHook?.ReloadSettings();
                        _process.RefreshActiveWindowAdapters();
                    }
                    break;
                case IpcMessageId.RearmHooks:
                    // Handled on the hook process's own message thread: a low-level hook is dispatched to
                    // the thread that installed it, so re-installing here on the pipe reader would put the
                    // callback on a thread with no message pump and drop it all over again.
                    _process.RearmHooks();
                    break;
                case IpcMessageId.SetHotkeysDisabled:
                    _process.IsHotkeysDisabledTemporarily = msg.BoolVal;
                    _process.KeyboardHook?.IsHotkeysDisabledTemporarily = msg.BoolVal;
                    break;
                case IpcMessageId.ExecuteInlineItem:
                case IpcMessageId.LocateInlineItem:
                case IpcMessageId.InlineSelectionChanged:
                case IpcMessageId.InlineSearchFinished:
                    InlineAdapterCommandHandler.Handle(_process, msg);
                    break;
                case IpcMessageId.ClearHookLog:
                    // Own process, own handle, so this is the only place hook.log can be truncated. What
                    // the App learns is that the write arrived; a failed truncation stays in this log.
                    Logger.ClearCurrentLog();
                    _process.KeyboardHook?.NotifyLogCleared();
                    break;
                case IpcMessageId.KillProcess:
                    {
                        var pid = (int)msg.ProcessId;
                        if (pid != 0)
                        {
                            ThreadPool.QueueUserWorkItem(_ =>
                            {
                                try
                                {
                                    // Kill only the target process, not its descendant tree: a process
                                    // can legitimately have unrelated child processes (e.g. a helper
                                    // tool launched through it), and entireProcessTree:true would take
                                    // those down too even though the user only asked to end this one.
                                    using var proc = System.Diagnostics.Process.GetProcessById(pid);
                                    if (!Services.Pipe.PipeClientIdentity.IsCurrentUsersProcess(proc))
                                        throw new UnauthorizedAccessException("Cannot terminate another user's or session's process.");
                                    proc.Kill();
                                    Logger.Log($"[HookCommandHandler] Killed process {pid} successfully", LogLevel.Info);
                                }
                                catch (Exception ex)
                                {
                                    Logger.Log($"[HookCommandHandler] Failed to kill process {pid}: {ex.Message}", LogLevel.Warn);
                                }
                            });
                        }
                    }
                    break;
            }
        }
        catch (Exception ex)
        {
            Logger.Log($"[HookCommandHandler] Error parsing IPC command {msg.Id}: {ex.Message}", LogLevel.Warn);
        }
    }
}
