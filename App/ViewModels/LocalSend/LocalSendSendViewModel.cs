using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Windows.Threading;
using Lertaro.App.Helpers;
using Lertaro.App.Services;
using Lertaro.Core.Services.LocalSend;
using Lertaro.Core.Services.LocalSend.Models;
namespace Lertaro.App.ViewModels.LocalSend;

public sealed class LocalSendSendViewModel : ViewModelBase, IDisposable
{
    private readonly ObservableCollection<LocalSendSendDeviceItem> _discoveredDevices = new();
    private readonly LocalSendSendProgressTracker _progressTracker = new();
    private string _textToSend = string.Empty;
    private bool _isSending;
    private int _currentStep;
    private bool _isFromAction;
    private CancellationTokenSource? _cts;
    private LocalSendSendProgressArgs? _pendingProgress;
    private bool _progressDispatchQueued;
    private readonly LocalSendDiscoveryService? _discoveryService;
    public event EventHandler? SendSuccessCompleted;
    public LocalSendSendViewModel(
        IEnumerable<string>? initialFiles = null,
        string? initialText = null,
        LocalSendSendMode? initialMode = null)
    {
        if (initialFiles != null)
            foreach (var path in initialFiles)
                CollectedItems.Add(new LocalSendCollectedItem(path, System.IO.Directory.Exists(path)));
        var hasFiles = CollectedItems.Count != 0;
        var hasText = !string.IsNullOrEmpty(initialText);
        _isFromAction = hasFiles || hasText;
        _currentStep = _isFromAction ? 1 : 0;
        _selectedMode = initialMode == LocalSendSendMode.Text || (initialMode == null && hasText && !hasFiles) ? 1 : 0;
        _textToSend = initialText ?? string.Empty;
        DiscoveredDevices = new ReadOnlyObservableCollection<LocalSendSendDeviceItem>(_discoveredDevices);
        CancelCommand = new RelayCommand(ExecuteCancel);
        _discoveryService = LocalSendServiceManager.Instance.DiscoveryService;
        if (_discoveryService != null)
        {
            _discoveryService.DeviceListChanged += OnDiscoveredDevicesChanged;
            OnDiscoveredDevicesChanged(this, EventArgs.Empty);
        }
    }
    private void OnDiscoveredDevicesChanged(object? sender, EventArgs e)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher == null) return;
        dispatcher.BeginInvoke(new Action(() =>
        {
            var discovery = LocalSendServiceManager.Instance.DiscoveryService;
            if (discovery == null) return;
            LocalSendDiscoveredDeviceSynchronizer.Synchronize(_discoveredDevices, discovery.DiscoveredDevices);
        }));
    }
    public event EventHandler? SendingStarted;
    private int _selectedMode; // 0 = Files, 1 = Text
    public int SelectedMode
    {
        get => _selectedMode;
        set
        {
            if (!SetProperty(ref _selectedMode, value)) return;
            OnPropertyChanged(nameof(IsFilesMode));
            OnPropertyChanged(nameof(IsTextMode));
            OnPropertyChanged(nameof(CanGoNextStep));
        }
    }
    public bool IsFilesMode => _selectedMode == 0;
    public bool IsTextMode => _selectedMode == 1;
    public LocalSendSendResult LastSendResult { get; internal set; } = LocalSendSendResult.Success;
    public int CurrentStep { get => _currentStep; set => SetProperty(ref _currentStep, value); }
    public bool IsFromAction => _isFromAction;
    public ObservableCollection<LocalSendCollectedItem> CollectedItems { get; } = new();
    internal IReadOnlyList<LocalSendCollectedItem> TargetFiles => IsFilesMode ? CollectedItems : [];
    public ObservableCollection<LocalSendSendFileItem> TransferItems => _progressTracker.Items;
    public ReadOnlyObservableCollection<LocalSendSendDeviceItem> DiscoveredDevices { get; }
    public string ConfirmedCounterText => $"({_progressTracker.ConfirmedCount}/{_progressTracker.Items.Count})";
    public string TextToSend
    {
        get => _textToSend;
        set { if (SetProperty(ref _textToSend, value)) OnPropertyChanged(nameof(CanGoNextStep)); }
    }
    public bool CanGoNextStep => IsFilesMode ? CollectedItems.Count > 0 : !string.IsNullOrWhiteSpace(_textToSend);
    public bool AddPaths(IEnumerable<string> paths)
    {
        SelectedMode = 0; // Auto switch to Files mode when dropping/adding files
        var found = false;
        foreach (var p in paths)
        {
            if (string.IsNullOrEmpty(p)) continue;
            var isDir = System.IO.Directory.Exists(p);
            if (!isDir && !System.IO.File.Exists(p)) continue;
            found = true;
            if (!CollectedItems.Any(i => string.Equals(i.Path, p, StringComparison.OrdinalIgnoreCase)))
                CollectedItems.Add(new LocalSendCollectedItem(p, isDir));
        }
        OnPropertyChanged(nameof(CanGoNextStep));
        return found;
    }
    internal void AddImage(string extension, byte[] data)
    {
        var stem = $"clipboard-{DateTime.Now:yyyyMMdd-HHmmss}";
        var name = stem + extension;
        for (var n = 2; CollectedItems.Any(i => string.Equals(i.DisplayName, name, StringComparison.OrdinalIgnoreCase)); n++)
            name = $"{stem}-{n}{extension}";
        CollectedItems.Add(new LocalSendCollectedItem(name, false) { ImageBytes = data });
        OnPropertyChanged(nameof(CanGoNextStep));
    }
    public void SetMode(LocalSendSendMode mode, string? text = null, bool proceed = false)
    {
        SelectedMode = mode == LocalSendSendMode.Text ? 1 : 0;
        if (mode == LocalSendSendMode.Text) TextToSend = text ?? string.Empty;
        _isFromAction = proceed;
        CurrentStep = proceed ? 1 : 0;
        OnPropertyChanged(nameof(IsFromAction));
    }
    public void RemoveCollectedItem(LocalSendCollectedItem item)
    {
        CollectedItems.Remove(item);
        OnPropertyChanged(nameof(CanGoNextStep));
    }
    public void ProceedToStep1()
    {
        if (IsFilesMode) _textToSend = string.Empty;
        CurrentStep = 1;
    }
    public void ReturnToStep0()
    {
        if (IsSending) return;
        ReleaseImageTransfer();
        _pendingProgress = null;
        _progressTracker.Items.Clear();
        _isFromAction = false;
        OnPropertyChanged(nameof(IsFromAction));
        SpeedText = string.Empty;
        LastSendResult = LocalSendSendResult.Success;
        CurrentStep = 0;
        NotifyTransferListChanged();
    }
    public bool IsSending { get => _isSending; private set => SetProperty(ref _isSending, value); }
    private LocalSendTransferStage _transferStage = LocalSendTransferStage.Transferring;
    public LocalSendTransferStage TransferStage { get => _transferStage; private set => SetProperty(ref _transferStage, value); }
    private string _speedText = string.Empty;
    public string SpeedText { get => _speedText; private set => SetProperty(ref _speedText, value); }
    public async Task StartSendBatchAsync(List<LocalSendSendDeviceItem> selectedDevices)
    {
        if (IsSending || selectedDevices == null || selectedDevices.Count == 0) return;
        IsSending = true;
        TransferStage = LocalSendTransferStage.WaitingForConfirmation;
        // The window stays open after a transfer, so without this every batch in the session leaked its
        // source (and the kernel event it allocates lazily) until the view-model was disposed.
        _cts?.Dispose();
        _cts = new CancellationTokenSource();
        var allSuccess = true;
        for (var dIdx = 0; dIdx < selectedDevices.Count; dIdx++)
        {
            if (_cts.IsCancellationRequested) break;
            var deviceItem = selectedDevices[dIdx];
            var devHeader = selectedDevices.Count > 1 ? $"[{dIdx + 1}/{selectedDevices.Count}] {deviceItem.Alias}: " : string.Empty;
            LastSendResult = await SendToSingleDeviceAsync(deviceItem, devHeader);
            if (LastSendResult != LocalSendSendResult.Success) allSuccess = false;
        }
        IsSending = false;
        SpeedText = string.Empty;
        if (allSuccess && !_cts.IsCancellationRequested)
        {
            SendSuccessCompleted?.Invoke(this, EventArgs.Empty);
        }
    }
    private async Task<LocalSendSendResult> SendToSingleDeviceAsync(LocalSendSendDeviceItem item, string prefix)
    {
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        long lastBytes = 0;
        double currentSpeed = 0;
        try
        {
            LocalSendSendResult result;
            string? errDetails;
            var isSendingText = IsTextMode || (TargetFiles.Count == 0 && !string.IsNullOrWhiteSpace(TextToSend));
            if (isSendingText)
            {
                var textName = TranslationManager.Instance["Settings_LocalSend_Text"];
                _progressTracker.PrepareText(TextToSend, textName);
                NotifyTransferListChanged();
                (result, errDetails) = await LocalSendServiceManager.Instance.SendTextAsync(
                    item.Device, TextToSend, item.Pin, _cts?.Token ?? CancellationToken.None);
                if (result == LocalSendSendResult.Success)
                {
                    _progressTracker.MarkConfirmed(new LocalSendFileConfirmationArgs("text", textName, 1, 1), TranslationManager.Instance["Settings_LocalSend_Completed"]);
                    NotifyTransferListChanged();
                }
                else
                {
                    HandleResult(result, errDetails);
                }
                return result;
            }
            else
            {
                var filesList = TargetFiles.SelectMany(i => i.Expand(_cts!.Token)).ToList();
                _progressTracker.PrepareFiles(filesList);
                NotifyTransferListChanged();
                (result, errDetails) = await LocalSendServiceManager.Instance.SendSourcesAsync(
                    item.Device, filesList, item.Pin,
                    args =>
                    {
                        // One dispatcher post per 512 KB chunk meant a multi-GB folder on NVMe queued
                        // thousands of operations per second on the UI thread -- each doing a translation
                        // lookup, a tracker update and a transfer-list re-evaluation -- which starves the
                        // thread that has to render the progress. Coalesced the same way the receive side
                        // is (LocalSendAppEventHandler.OnProgressChanged): keep the latest args, let one
                        // post cover everything that arrived while it was in flight.
                        _pendingProgress = args;
                        if (_progressDispatchQueued)
                            return;

                        _progressDispatchQueued = true;
                        System.Windows.Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                        {
                            _progressDispatchQueued = false;
                            if (_pendingProgress is not { } progress)
                                return;

                            TransferStage = progress.Stage;
                            var elapsedSec = stopwatch.Elapsed.TotalSeconds;
                            if (elapsedSec >= 0.3 || lastBytes == 0)
                            {
                                var bytesDelta = progress.BytesSent - lastBytes;
                                currentSpeed = elapsedSec > 0 && bytesDelta > 0 ? bytesDelta / elapsedSec : currentSpeed;
                                lastBytes = progress.BytesSent;
                                stopwatch.Restart();
                            }
                            SpeedText = currentSpeed > 0 ? $"{LocalSendSendPresentation.FormatBytes((long)currentSpeed)}/s" : string.Empty;
                            _progressTracker.UpdateProgress(progress, TranslationManager.Instance["Settings_LocalSend_Waiting"]);
                            NotifyTransferListChanged();
                            SendingStarted?.Invoke(this, EventArgs.Empty);
                        }));
                    },
                    confirmation => System.Windows.Application.Current.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (confirmation.Result == LocalSendSendResult.Success)
                            _progressTracker.MarkConfirmed(confirmation, TranslationManager.Instance["Settings_LocalSend_Completed"]);
                        else
                            _progressTracker.MarkFailed(confirmation, LocalSendSendPresentation.GetStatus(confirmation.Result, confirmation.Error, string.Empty));
                        NotifyTransferListChanged();
                    })),
                    _cts?.Token ?? CancellationToken.None);
            }
            HandleResult(result, errDetails);
            return result;
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
        {
            if (_cts != null && _cts.IsCancellationRequested)
            {
                _progressTracker.MarkPending(TranslationManager.Instance["Settings_LocalSend_Canceled"]);
                NotifyTransferListChanged();
                return LocalSendSendResult.Canceled;
            }
            _progressTracker.MarkPending(TranslationManager.Instance["Settings_LocalSend_Declined"]);
            NotifyTransferListChanged();
            return LocalSendSendResult.Declined;
        }
        catch (Exception)
        {
            _progressTracker.MarkPending(TranslationManager.Instance["Settings_LocalSend_ConnectionError"]);
            NotifyTransferListChanged();
            return LocalSendSendResult.Error;
        }
    }
    private void HandleResult(LocalSendSendResult result, string? errDetails)
    {
        if (result != LocalSendSendResult.Success)
        {
            _progressTracker.MarkPending(LocalSendSendPresentation.GetStatus(result, errDetails, string.Empty));
            NotifyTransferListChanged();
        }
    }
    private void NotifyTransferListChanged() => OnPropertyChanged(nameof(ConfirmedCounterText));
    public ICommand CancelCommand { get; }
    private void ExecuteCancel() { try { _cts?.Cancel(); } catch (ObjectDisposedException) { } }
    private void ReleaseImageTransfer()
    {
        if (_cts != null && CollectedItems.Any(i => i.ImageBytes != null) && LocalSendServiceManager.Instance.HasRetryableFileSend)
            LocalSendServiceManager.Instance.ReleaseFileSendClient();
    }
    public void Dispose()
    {
        ReleaseImageTransfer();
        CollectedItems.Clear();
        _discoveryService?.DeviceListChanged -= OnDiscoveredDevicesChanged;
        try { _cts?.Cancel(); } catch (ObjectDisposedException) { }
        _cts?.Dispose();
        _cts = null;
    }
}
