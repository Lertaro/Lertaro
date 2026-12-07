using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Lertaro.Core.Indexer.Usn;

namespace Lertaro.Core.DriveMonitoring;

public class UsnMonitor : IDisposable
{
    private readonly string _drive;
    private readonly ulong _journalId;
    private long _startUsn;
    private readonly UsnIndexer _indexer;
    private readonly CancellationToken _token;
    // The caller's token, not the loop's: a give-up arms a recovery that has to outlive this monitor, and
    // the loop token is cancelled as soon as the monitor is disposed. See DriveArrivalRecovery.
    private readonly CancellationToken _parentToken;
    private readonly Action<string>? _onReindexRequired;
    private readonly Func<SafeFileHandle, bool>? _onVolumeOpened;
    private readonly UsnMonitorHandleState _handleState = new();
    // Own token (linked to the caller's), so Dispose can stop the loop itself -- see MonitorLoopJoin.
    private readonly CancellationTokenSource _loopCts;
    private Task _loop = Task.CompletedTask;
    private int _disposed;

    public UsnMonitor(
        string drive,
        ulong journalId,
        long startUsn,
        UsnIndexer indexer,
        CancellationToken token,
        Action<string>? onReindexRequired = null)
        : this(drive, journalId, startUsn, indexer, token, onReindexRequired, null)
    {
    }

    internal UsnMonitor(string drive, ulong journalId, long startUsn, UsnIndexer indexer,
        CancellationToken token, Action<string>? onReindexRequired, Func<SafeFileHandle, bool>? onVolumeOpened)
    {
        _drive = drive;
        _journalId = journalId;
        _startUsn = startUsn;
        _indexer = indexer;
        _parentToken = token;
        _loopCts = CancellationTokenSource.CreateLinkedTokenSource(token);
        _token = _loopCts.Token;
        _onReindexRequired = onReindexRequired;
        _onVolumeOpened = onVolumeOpened;
    }

    public void Dispose()
    {
        // Idempotent: the PnP removal path disposes the monitor but keeps its registration, so a later stop
        // disposes this instance again (see DriveMonitorRegistration.DisposeMonitor).
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        _handleState.Dispose();
        // Drain the loop before returning: the caller disposes this drive's LiveIndex next, and a batch
        // applied into a disposed index is the crash MonitorLoopJoin exists to prevent.
        MonitorLoopJoin.Stop(_loop, _loopCts, _drive);
    }

    public void Start() => _loop = Task.Run(async () =>
                                {
                                    try
                                    {
                                        await MonitorLoop();
                                    }
                                    catch (OperationCanceledException)
                                    {
                                        Logger.Log($"[Monitor] Monitoring on drive {_drive} cancelled successfully.");
                                    }
                                    catch (Exception ex)
                                    {
                                        Logger.Log($"[Monitor] Critical loop failure on drive {_drive}: {ex}", LogLevel.Error);
                                    }
                                }, _token);

    private async Task MonitorLoop()
    {
        Logger.Log($"[Monitor] Started real-time monitoring on drive {_drive} from USN {_startUsn}...");
        var volumePath = $"\\\\.\\{_drive}:";
        var recordVersion = UsnJournalRead.RecordVersion(new DriveInfo(_drive).DriveFormat);
        var handle = OpenVolume(volumePath);
        if (handle.IsInvalid)
        {
            Logger.Log($"[Monitor] Failed to open drive {_drive} handle for monitoring.", LogLevel.Error);
            handle.Dispose();
            return;
        }
        if (Volatile.Read(ref _disposed) != 0)
        {
            handle.Dispose();
            return;
        }
        if (!TrackVolumeHandle(handle))
            return;

        var outBuf = new byte[64 * 1024];
        var consecutiveUnexpectedErrors = 0;

        try
        {
            while (!_token.IsCancellationRequested)
            {
                try
                {
                    var previousUsn = _startUsn;
                    var success = UsnJournalRead.Read(handle, _startUsn, _journalId, recordVersion, outBuf, out var bytesReturned);

                    if (!success)
                    {
                        var err = Marshal.GetLastWin32Error();
                        _token.ThrowIfCancellationRequested();
                        Logger.Log($"[Monitor] FSCTL_READ_USN_JOURNAL error on drive {_drive}: {err}", LogLevel.Warn);
                        if (IsJournalReindexError(err))
                        {
                            Logger.Log($"[Monitor] USN journal invalidated on drive {_drive} (error {err}). Stopping monitor for re-index.", LogLevel.Error);
                            _onReindexRequired?.Invoke(_drive);
                            break;
                        }
                        handle = await RecoverVolumeHandle(volumePath, handle, err);
                        if (handle.IsInvalid)
                            break;
                        continue;
                    }

                    await ProcessReadBuffer(outBuf, (int)bytesReturned, previousUsn);
                    // A successful read/reopen is not a successful apply. Resetting before this await
                    // let the same failing batch replay forever with the counter stuck at one (#597).
                    consecutiveUnexpectedErrors = 0;
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Logger.Log($"[Monitor] Unexpected error in monitor loop on drive {_drive}: {ex}", LogLevel.Error);
                    await Task.Delay(2000, _token);
                    consecutiveUnexpectedErrors++;
                    if (consecutiveUnexpectedErrors > 10)
                    {
                        Logger.Log($"[Monitor] Too many consecutive unexpected errors on drive {_drive}. Stopping monitor.", LogLevel.Error);
                        // Stopping alone leaves a still-mounted drive with a frozen index nobody
                        // reconciles, and on a drive that is already gone it leaves no waiter for the
                        // re-insertion. Same settle as the reopen give-up below, and off this thread for
                        // the same reason: the re-index may dispose this monitor while the loop unwinds.
                        _ = Task.Run(() => DriveArrivalRecovery.SettleMonitorGiveUp(_indexer, _drive, _parentToken, _onReindexRequired));
                        break;
                    }
                }
            }
        }
        finally
        {
            _handleState.Clear(handle);
            handle.Dispose();
        }

        Logger.Log($"[Monitor] Stopped monitoring on drive {_drive}.");
    }

    private async Task ProcessReadBuffer(byte[] outBuf, int returnedSize, long previousUsn)
    {
        if (returnedSize > 8)
        {
            var nextUsn = BitConverter.ToInt64(outBuf, 0);
            var offset = 8;
            var records = new List<ParsedUsnRecord>();
            var failedRecords = 0;

            while (offset < returnedSize)
            {
                if (offset + 4 > returnedSize)
                    break;

                var recordLen = BitConverter.ToUInt32(outBuf, offset);
                if (recordLen == 0 || offset + recordLen > returnedSize)
                    break;

                var recordSpan = new ReadOnlySpan<byte>(outBuf, offset, (int)recordLen);
                try
                {
                    records.Add(UsnRecordParser.ParseRecord(recordSpan));
                }
                catch (Exception ex)
                {
                    failedRecords++;
                    Logger.Log($"[Monitor] Record parse error during monitoring on {_drive}: {ex}", LogLevel.Error);
                }

                offset += (int)recordLen;
            }

            // Advance the watermark only after a successful apply. If ApplyUsnRecords throws, keep the
            // old _startUsn so the next read replays this batch instead of dropping it forever. A false
            // return (this drive's LiveIndex was gone) still moves _startUsn on, because replaying a batch
            // nothing can accept would wedge this loop, but ApplyUsnRecords pins the drive's DURABLE
            // watermark in that case, so the next cold start replays it from the cache file instead.
            if (records.Count > 0 && _indexer.ApplyUsnRecords(_drive, records))
                _indexer.AdvanceJournalWatermark(_drive, _journalId, nextUsn);

            if (failedRecords > 0)
            {
                // Partial apply: the watermark must advance past the unreadable records (they would
                // fail deterministically on replay and wedge the monitor on the same batch), so whatever
                // changes they described are lost to the incremental index. Queue a rebuild so a full
                // scan recovers them -- rare enough (the parser handles every shipped USN record version)
                // that the rebuild cost is the right trade-off for silent gaps. This is checked for the
                // whole batch, not only when at least one record parsed: a batch where every record was
                // unreadable used to take the "nothing to apply" path below, advance the watermark past
                // all of them, and queue nothing -- the exact silent gap the rebuild exists to recover.
                Logger.Log($"[Monitor] {failedRecords} unreadable record(s) on {_drive}; queuing a rebuild to recover the skipped changes.", LogLevel.Error);
                _onReindexRequired?.Invoke(_drive);
            }

            _startUsn = nextUsn;

            if (_startUsn == previousUsn)
                await Task.Delay(1000, _token);
            else if (records.Count == 0)
                await Task.Delay(200, _token);
            return;
        }

        if (returnedSize == 8)
            _startUsn = BitConverter.ToInt64(outBuf, 0);

        await Task.Delay(500, _token);
    }
    // Share deletion, but still close on QUERYREMOVE: sharing flags do not replace releasing a device.
    private static SafeFileHandle OpenVolume(string volumePath) => Win32Api.CreateFileW(
        volumePath,
        Win32Api.GENERIC_READ,
        Win32Api.FILE_SHARE_READ | Win32Api.FILE_SHARE_WRITE | Win32Api.FILE_SHARE_DELETE,
        IntPtr.Zero,
        Win32Api.OPEN_EXISTING,
        0,
        IntPtr.Zero);

    private async Task<SafeFileHandle> RecoverVolumeHandle(string volumePath, SafeFileHandle oldHandle, int lastError)
    {
        oldHandle.Dispose();
        _handleState.Clear(oldHandle);

        if (!IsRecoverableVolumeError(lastError))
        {
            Logger.Log($"[Monitor] Non-recoverable USN journal error on drive {_drive}: {lastError}. Stopping monitor.", LogLevel.Error);
            return new SafeFileHandle(IntPtr.Zero, ownsHandle: true);
        }

        for (var attempt = 1; attempt <= 30 && !_token.IsCancellationRequested; attempt++)
        {
            await Task.Delay(2000, _token);
            var handle = OpenVolume(volumePath);
            if (handle.IsInvalid)
            {
                handle.Dispose();
                if (attempt == 1 || attempt % 5 == 0)
                    Logger.Log($"[Monitor] Drive {_drive} not ready; reopen attempt {attempt}/30.", LogLevel.Warn);
                continue;
            }

            // Disposed while this thread slept: UsnMonitorHandleState.Dispose has already run, so a handle set
            // now has no owner left to close it and survives until the process exits.
            if (Volatile.Read(ref _disposed) != 0)
            {
                handle.Dispose();
                return new SafeFileHandle(IntPtr.Zero, ownsHandle: true);
            }

            if (!TrackVolumeHandle(handle))
                return new SafeFileHandle(IntPtr.Zero, ownsHandle: true);

            var journal = UsnJournalInfo.TryQuery(handle);
            if (journal is { } info && info.JournalId == _journalId)
            {
                // FirstUsn, not LowestValidUsn: the latter is 0 on a live NTFS journal, so this check used
                // to pass for every already-wrapped position and the next read answered 1181 instead.
                if (!info.Contains(_startUsn))
                {
                    handle.Dispose();
                    _handleState.Clear(handle);
                    Logger.Log($"[Monitor] USN {_startUsn} on drive {_drive} is outside journal range {info.FirstUsn}..{info.NextUsn}. Stopping monitor for re-index.", LogLevel.Error);
                    _onReindexRequired?.Invoke(_drive);
                    return new SafeFileHandle(IntPtr.Zero, ownsHandle: true);
                }

                Logger.Log($"[Monitor] Reopened drive {_drive}; resuming from USN {_startUsn}.");
                return handle;
            }

            handle.Dispose();
            _handleState.Clear(handle);
            if (journal.HasValue)
            {
                Logger.Log($"[Monitor] Journal ID changed on drive {_drive}. Stopping monitor for re-index.", LogLevel.Error);
                _onReindexRequired?.Invoke(_drive);
                return new SafeFileHandle(IntPtr.Zero, ownsHandle: true);
            }
        }

        Logger.Log($"[Monitor] Drive {_drive} did not recover after reopen attempts. Stopping monitor.", LogLevel.Error);
        // Stopping alone leaves the drive with a frozen index nobody reconciles -- see DriveArrivalRecovery.
        // Off this thread because the re-index it may ask for disposes this monitor, and MonitorLoopJoin
        // would otherwise wait on the very loop task it is called from.
        _ = Task.Run(() => DriveArrivalRecovery.SettleMonitorGiveUp(_indexer, _drive, _parentToken, _onReindexRequired));
        return new SafeFileHandle(IntPtr.Zero, ownsHandle: true);
    }

    private static bool IsRecoverableVolumeError(int err) =>
        err is Win32Api.ERROR_NOT_READY or Win32Api.ERROR_INVALID_HANDLE or Win32Api.ERROR_DEVICE_NOT_CONNECTED;
    private static bool IsJournalReindexError(int err) =>
        err is Win32Api.ERROR_JOURNAL_DELETE_IN_PROGRESS or Win32Api.ERROR_JOURNAL_NOT_ACTIVE or Win32Api.ERROR_JOURNAL_ENTRY_DELETED;

    internal bool TrackVolumeHandle(SafeFileHandle handle)
    {
        if (!_handleState.TrySet(handle))
            return false;
        if (_onVolumeOpened == null || _onVolumeOpened(handle))
            return true;

        _handleState.Clear(handle);
        handle.Dispose();
        Logger.Log($"[Monitor] Drive {_drive}: stopping because removal notification could not be attached to the current handle.", LogLevel.Error);
        return false;
    }
}
