namespace Lertaro.App.ViewModels.Settings;

public enum SettingsAutoSaveStatus
{
    Idle,
    Pending,
    Saving,
    Saved,
    Blocked,
    Error
}

/// <summary>
/// Debounces instant personal-settings edits into batched saves while respecting validation gates.
/// Expensive operations (drive indexing, exclusion rebuilds, plugin assembly restart) stay outside this
/// coordinator and use explicit scoped confirmation banners instead.
/// </summary>
public sealed class SettingsAutoSaveCoordinator : IDisposable
{
    private readonly TimeSpan _debounceDelay;
    private readonly Func<bool> _canSave;
    private readonly Func<Task<bool>> _saveAsync;
    private readonly object _gate = new();
    private CancellationTokenSource? _pendingCts;
    private bool _hasPendingChanges;
    private bool _isDisposed;
    private SettingsAutoSaveStatus _status = SettingsAutoSaveStatus.Idle;

    public SettingsAutoSaveCoordinator(
        TimeSpan debounceDelay,
        Func<bool> canSave,
        Func<Task<bool>> saveAsync)
    {
        _debounceDelay = debounceDelay;
        _canSave = canSave;
        _saveAsync = saveAsync;
    }

    public event Action<SettingsAutoSaveStatus>? StatusChanged;

    public SettingsAutoSaveStatus Status
    {
        get
        {
            lock (_gate)
                return _status;
        }
    }

    public bool HasPendingChanges
    {
        get
        {
            lock (_gate)
                return _hasPendingChanges;
        }
    }

    public void NotifyChanged()
    {
        CancellationToken token;
        lock (_gate)
        {
            if (_isDisposed)
                return;

            _hasPendingChanges = true;
            _pendingCts?.Cancel();
            _pendingCts?.Dispose();
            _pendingCts = new CancellationTokenSource();
            token = _pendingCts.Token;
        }

        if (!_canSave())
        {
            SetStatus(SettingsAutoSaveStatus.Blocked);
            return;
        }

        SetStatus(SettingsAutoSaveStatus.Pending);
        _ = RunDebouncedAsync(token);
    }

    public void RetryIfBlocked()
    {
        bool shouldReschedule;
        lock (_gate)
            shouldReschedule = !_isDisposed && _hasPendingChanges && _status == SettingsAutoSaveStatus.Blocked;

        if (shouldReschedule && _canSave())
            NotifyChanged();
    }

    public async Task<bool> FlushAsync()
    {
        lock (_gate)
        {
            if (_isDisposed || !_hasPendingChanges)
                return true;

            _pendingCts?.Cancel();
            _pendingCts?.Dispose();
            _pendingCts = null;
        }

        return await ExecuteSaveAsync().ConfigureAwait(false);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_isDisposed)
                return;
            _isDisposed = true;
            _pendingCts?.Cancel();
            _pendingCts?.Dispose();
            _pendingCts = null;
        }
    }

    private async Task RunDebouncedAsync(CancellationToken token)
    {
        try
        {
            if (_debounceDelay > TimeSpan.Zero)
                await Task.Delay(_debounceDelay, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (token.IsCancellationRequested)
            return;

        await ExecuteSaveAsync().ConfigureAwait(false);
    }

    private async Task<bool> ExecuteSaveAsync()
    {
        if (!_canSave())
        {
            SetStatus(SettingsAutoSaveStatus.Blocked);
            return false;
        }

        lock (_gate)
        {
            if (_isDisposed || !_hasPendingChanges)
                return true;
            _hasPendingChanges = false;
        }

        SetStatus(SettingsAutoSaveStatus.Saving);
        try
        {
            var ok = await _saveAsync().ConfigureAwait(false);
            if (!ok)
            {
                lock (_gate)
                    _hasPendingChanges = true;
                SetStatus(SettingsAutoSaveStatus.Error);
                return false;
            }

            SetStatus(SettingsAutoSaveStatus.Saved);
            return true;
        }
        catch
        {
            lock (_gate)
                _hasPendingChanges = true;
            SetStatus(SettingsAutoSaveStatus.Error);
            return false;
        }
    }

    private void SetStatus(SettingsAutoSaveStatus next)
    {
        bool changed;
        lock (_gate)
        {
            changed = _status != next;
            _status = next;
        }

        if (changed)
            StatusChanged?.Invoke(next);
    }
}
