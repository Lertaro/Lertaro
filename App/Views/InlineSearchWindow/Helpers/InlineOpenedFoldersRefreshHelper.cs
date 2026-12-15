using System.Runtime.CompilerServices;
using System.Windows;
using Lertaro.Core.Wire;

namespace Lertaro.App.Views.InlineSearchWindow.Helpers;

// Refreshes the empty inline list from Hook snapshots; callbacks may arrive off the UI thread. Request
// once per display session rather than once per host HWND: the cached card is reused across summons, so
// a dialog re-summoned after its first snapshot came back empty used to stay empty for its whole
// lifetime. Repeated visibility passes within one session still skip the request to avoid slow external
// tool queries and block interaction.
internal static class InlineOpenedFoldersRefreshHelper
{
    private sealed class SessionState
    {
        public bool Requested;
    }

    // Per card window instance, whether the current display session has already asked the Hook.
    private static readonly ConditionalWeakTable<Window, SessionState> States = [];

    // Called from InlineSearchWindow.BeginSession() for every summon: the next visible pass asks the
    // Hook again, even when the host HWND is the same one the previous session was docked to.
    public static void BeginSession(Window window) => States.GetOrCreateValue(window).Requested = false;

    public static void Attach(Lertaro.App.InlineSearchWindow window)
    {
        var hookClient = App.HookClient;
        var state = States.GetOrCreateValue(window);

        void RequestSnapshotForSession()
        {
            // Unsent means unrecorded too: a card first shown while the Hook pipe was down used to be marked
            // as asked for and then never asked again for the rest of its life.
            if (hookClient?.IsConnected != true || state.Requested)
                return;

            state.Requested = true;
            hookClient.SendMessage(new IpcMessage { Id = IpcMessageId.RequestOpenedFolders });
        }

        void RefreshEmptyState()
        {
            if (window.IsVisible)
                window.ViewModel.Search.RefreshEmptyState();
        }

        void OnVisibleChanged(object? sender, DependencyPropertyChangedEventArgs args)
        {
            if (!window.IsVisible)
                return;

            RefreshEmptyState();
            RequestSnapshotForSession();
        }

        void OnSnapshotCaptured(IReadOnlyList<string> _, IReadOnlyList<long> __)
        {
            // Queue behind PluginSdkBridge.UpdateOpenedFolders, which is subscribed to the same event
            // and updates the store that ExplorerPathService reads.
            if (!window.Dispatcher.HasShutdownStarted)
                window.Dispatcher.BeginInvoke(new Action(RefreshEmptyState));
        }

        void OnClosed(object? sender, EventArgs args)
        {
            window.IsVisibleChanged -= OnVisibleChanged;
            window.Closed -= OnClosed;
            hookClient?.OnOpenedFoldersCaptured -= OnSnapshotCaptured;
            States.Remove(window);
        }

        window.IsVisibleChanged += OnVisibleChanged;
        window.Closed += OnClosed;
        hookClient?.OnOpenedFoldersCaptured += OnSnapshotCaptured;
    }
}
