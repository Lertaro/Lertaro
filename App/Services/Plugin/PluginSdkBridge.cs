using Lertaro.Core;
using Lertaro.Core.SearchIndex;
using Lertaro.Core.Services.Plugin.DirectoryIndex;
using Lertaro.App.Helpers;
using Lertaro.App.Services.AppWindow;
using Lertaro.App.ViewModels.Settings.Plugins;
namespace Lertaro.App.Services.Plugin;

/// <summary>
/// Bridges PluginSdk's static service delegates (settings, history, favorites, fuzzy-match,
/// highlight-mask, directory search) to their Core/App implementations. Kept separate from
/// <see cref="PluginManager"/>'s own job (plugin loading, registration, enabled-state filtering)
/// since none of these delegates have anything to do with plugin lifecycle itself.
/// </summary>
internal static class PluginSdkBridge
{
    private static readonly OpenedFolderSnapshotStore OpenedFolderSnapshots = new();

    internal static void ConfigureExplorerPathTracking() =>
        InlineSearchManager.Instance.ExplorerTracker.PathNormalizer = ExplorerPathValidator.NormalizeDirectory;

    internal static void UpdateOpenedFolders(IReadOnlyList<string> paths, IReadOnlyList<long> hwnds) =>
        OpenedFolderSnapshots.Update(paths, hwnds);

    public static void Initialize(PluginManager manager)
    {
        // Wire up the settings delegate for plugins using the in-memory UserSettings cache.
        PluginSdk.Services.PluginSettingsService.GetSettingFunc = manager.GetPluginSetting;
        PluginSdk.Services.PluginSettingsService.SetSettingFunc = manager.SetPluginSetting;
        PluginSdk.Services.PluginSettingsService.IsComponentEnabledFunc = (dllName, componentType, componentName) =>
        {
            if (!Enum.TryParse<PluginComponentType>(componentType, out var parsedType))
                return true;
            return manager.IsComponentEnabled(dllName, parsedType, componentName);
        };
        PluginSdk.Services.UserDataService.GetUserDataDirectoryFunc = () => Logger.UserDataDir;
        PluginSdk.Services.UserDataService.GetSharedDataDirectoryFunc = () => Logger.SharedDataDir;
        PluginSdk.Services.AppLifecycleService.RequestRestartFunc = AppLifecycle.AppRestartService.RequestRestart;
        PluginSdk.Services.MemoryMaintenanceService.RequestTrimAction = IdleWorkingSetTrimmer.RequestTrim;
        PluginSdk.Services.SettingsWindowService.ShowWindowFunc = targetSection =>
        {
            if (System.Windows.Application.Current == null) return false;
            AppWindowManager.ShowSettingsWindow(targetSection);
            return true;
        };
        PluginSdk.Services.SettingsWindowService.ShowEntryFunc = entry =>
        {
            if (System.Windows.Application.Current == null) return false;
            AppWindowManager.ShowSettingsWindowEntry(entry.Index);
            return true;
        };

        // Wire up the runtime field-prompt delegate, reusing the Settings UI's own field rendering.
        PluginSdk.Services.PluginPromptService.PromptFunc = Views.Controls.Dialogs.PluginFieldPromptWindow.ShowPrompt;

        // Route Flow plugin message boxes through the host's themed dialog instead of the system dialog.
        PluginSdk.Services.PluginMessageBoxService.ShowFunc =
            (messageBoxText, caption, button, icon, _) =>
                Views.Controls.Dialogs.CustomMessageBox.Show(messageBoxText, caption, button, icon);

        // Plugin notifications are the launcher's own windows, not the shell's: the toast pipeline cannot be
        // pointed at a chosen monitor, given an exact duration, or relied on to display at all outside a
        // packaged app. Whatever the SDK hands over as the calling assembly is what names the sender on the
        // card, so a plugin cannot pick the attribution a user reads.
        PluginSdk.Services.PluginNotificationService.ShowRequestFunc = Notifications.NotificationService.Show;

        // Wire up directory opening and file locating to respect configured file managers.
        PluginSdk.Services.ExplorerService.OpenDirectoryFunc = (directoryPath, fileNameOrFilePath) =>
        {
            string target;
            if (!string.IsNullOrWhiteSpace(fileNameOrFilePath))
            {
                var combined = System.IO.Path.IsPathRooted(fileNameOrFilePath)
                    ? fileNameOrFilePath
                    : System.IO.Path.Combine(directoryPath ?? string.Empty, fileNameOrFilePath);
                target = System.IO.File.Exists(combined) || System.IO.Directory.Exists(combined)
                    ? combined
                    : (directoryPath ?? fileNameOrFilePath);
            }
            else
            {
                target = directoryPath ?? string.Empty;
            }

            if (!string.IsNullOrWhiteSpace(target))
            {
                FileExecutor.LocateInExplorer(target);
            }
        };

        // Plugins that open a folder (a favorites menu, a directory hotlist) get the app's own folder
        // route, so the configured default file manager and the "new tab" option apply to them too --
        // plugins cannot reach FileExecutor, and calling the shell themselves skipped both.
        PluginSdk.Services.ExplorerService.OpenFolderFunc = path => FileExecutor.OpenFileOrFolder(path);

        // Wire up the history service delegate for plugins using Core SearchHistoryStore
        PluginSdk.Services.HistoryService.GetHistoryEntriesFunc = SearchHistoryStore.GetEntries;

        // A plugin asking for the clipboard gets the same read the quick window's auto-fill does, rather
        // than opening the clipboard itself on whichever thread it happens to be running.
        PluginSdk.Services.ClipboardService.GetTextFunc = ReadClipboardText;

        // Wire up the search query modification delegate for plugins
        PluginSdk.Services.SearchQueryService.ChangeQueryFunc = (query, requery) => System.Windows.Application.Current?.Dispatcher.Invoke(() =>
            {
                var quickWindow = System.Windows.Application.Current.Windows.OfType<QuickSearchWindow>().FirstOrDefault(w => w.IsVisible);
                if (quickWindow != null)
                {
                    quickWindow.TxtSearch.Text = query;
                    quickWindow.TxtSearch.CaretIndex = query.Length;
                    quickWindow.TxtSearch.Focus();
                    return;
                }

                var fullWindow = System.Windows.Application.Current.Windows.OfType<SearchWindow>().FirstOrDefault(w => w.IsVisible);
                if (fullWindow != null)
                {
                    fullWindow.SearchTextBox.Text = query;
                    fullWindow.SearchTextBox.CaretIndex = query.Length;
                    fullWindow.SearchTextBox.Focus();
                }
            });

        // Wire up the search window lifecycle and visibility delegates for plugins
        PluginSdk.Services.SearchWindowService.IsWindowVisibleFunc = () =>
        {
            if (System.Windows.Application.Current == null) return false;
            return System.Windows.Application.Current.Dispatcher.Invoke(() =>
            {
                if (System.Windows.Application.Current.MainWindow is QuickSearchWindow quickWindow && quickWindow.IsVisible)
                    return true;
                if (System.Windows.Application.Current.Windows.OfType<SearchWindow>().Any(w => w.IsVisible))
                    return true;
                return InlineSearchManager.Instance.IsInlineSearchActive;
            });
        };

        PluginSdk.Services.SearchWindowService.HideWindowFunc = () =>
        {
            if (System.Windows.Application.Current == null) return;
            System.Windows.Application.Current.Dispatcher.Invoke(() =>
            {
                if (System.Windows.Application.Current.MainWindow is QuickSearchWindow quickWindow && quickWindow.IsVisible)
                {
                    quickWindow.HideWindow();
                }
                foreach (var sw in System.Windows.Application.Current.Windows.OfType<SearchWindow>().Where(w => w.IsVisible))
                {
                    sw.Hide();
                }
                App.HideInlineSearch("PluginSearchWindowHide");
            });
        };

        PluginSdk.Services.SearchWindowService.ShowWindowFunc = (query) =>
        {
            if (System.Windows.Application.Current == null) return;
            System.Windows.Application.Current.Dispatcher.Invoke(() =>
            {
                if (System.Windows.Application.Current.MainWindow is QuickSearchWindow quickWindow)
                {
                    quickWindow.ShowWindow(query);
                }
            });
        };

        PluginSdk.Services.SearchWindowService.FocusQueryTextBoxFunc = () =>
        {
            if (System.Windows.Application.Current == null) return;
            System.Windows.Application.Current.Dispatcher.Invoke(() =>
            {
                if (System.Windows.Application.Current.MainWindow is QuickSearchWindow quickWindow && quickWindow.IsVisible)
                {
                    quickWindow.FocusSearch();
                    return;
                }
                var fullWindow = System.Windows.Application.Current.Windows.OfType<SearchWindow>().FirstOrDefault(w => w.IsVisible);
                if (fullWindow != null)
                {
                    fullWindow.SearchTextBox.Focus();
                    return;
                }
                if (InlineSearchManager.Instance.IsInlineSearchActive)
                {
                    InlineSearchManager.Instance.FocusSearchBox();
                }
            });
        };

        // Where the user was last browsing, from the same tracker the search context reads. Reached
        // through InlineSearchManager because that is what owns the tracker; it mirrors the Hook
        // process's live state, so this is a field read rather than a round trip.
        PluginSdk.Services.ExplorerPathService.GetLastActivePathFunc =
            () => InlineSearchManager.Instance.ExplorerTracker.LastActiveExplorerPath;
        PluginSdk.Services.ExplorerPathService.GetOpenedFolderPathsFunc = OpenedFolderSnapshots.GetPaths;

        // Wire up the favorites service delegate for plugins using Core UserSettings
        PluginSdk.Services.FavoritesService.GetFavoritesFunc = () =>
            UserSettings.Load().Favorites.Select(f => new PluginSdk.Models.FavoriteItem { Name = f.Name, Path = f.Path, Hotkey = f.Hotkey });
        PluginSdk.Services.FavoritesService.IsFavoriteFunc = IsFavoritePath;
        PluginSdk.Services.FavoritesService.AddFavoriteFunc = TryAddFavorite;

        // Wire up the fuzzy-match delegate for plugins wanting the host's own matching (with alias
        // fallback) instead of reimplementing a fuzzy matcher of their own
        PluginSdk.Services.FuzzyMatchService.IsMatchFunc = FuzzyMatcher.IsMatch;

        // The token prefix is a property of the search syntax, so a plugin that recognizes a query token
        // reads it here rather than storing its own copy. CoreExtensions used to store one
        // ("CustomFilterPrefix"); when the two drifted apart the host still lifted the word out of the
        // query, no provider claimed it, and the search returned nothing at all -- with no setting left to
        // explain why. Reading the host's value is what makes that state unreachable rather than documented.
        PluginSdk.Services.SearchSyntaxService.TokenPrefixFunc = () => GlobalTokenPrefix.Current;

        // Wire up the highlight-mask delegate so plugins share the exact same literal/fuzzy/alias
        // highlighting tiers (including CJK pinyin) as the host's own results, instead of each
        // reimplementing a literal-substring-only highlighter that misses fuzzy/alias matches
        PluginSdk.Services.FuzzyMatchService.GetHighlightMaskFunc = FuzzyMatcher.ComputeHighlightMask;
        PluginSdk.Services.FuzzyMatchService.GetMatchScoreFunc = FuzzyMatcher.ComputeMatchWeight;

        // Providers get the untouched box text so a trigger word they own is still there to recognise, and
        // with it the host's own trailing "<prefix>token" syntax. A provider that searches the remainder AS
        // TEXT (ContentSearch's full-text query) has to take the tokens back off. The tokenizer and the
        // prefix both come from their single source of truth (Core's QueryTokenScanner, and the prefix the
        // search syntax itself reads), so this wire-up carries no copy of either. The bypass marker goes
        // with the tokens: left in, it would be searched for as literal text no file name can contain.
        PluginSdk.Services.SearchQueryService.StripQueryTokensFunc = query =>
            Core.SearchIndex.Query.QueryTokenScanner.Scan(
                Core.SearchIndex.Query.QueryTokenScanner.StripHidden(
                    Core.SearchIndex.Query.QueryTokenScanner.StripExclusionBypass(query, out _), out _),
                GlobalTokenPrefix.Current).Text;

        // Wire up the directory search delegate for plugins using CoreDirectoryIndexManager
        PluginSdk.Services.DirectoryIndexerService.SearchPluginDirectoriesFunc = async (pluginId, query, token) =>
        {
            var results = await CoreDirectoryIndexManager.Instance.SearchPluginDirectoriesAsync(pluginId, query, token).ConfigureAwait(false);
            return results.Select(r => (PluginSdk.Abstractions.ISearchResult)new SimpleSearchResult
            {
                Name = r.Name,
                FullPath = r.Path,
                IsDir = r.IsDir
            }).ToList();
        };

        // Wire up index-backed directory enumeration, so a plugin listing a folder it cares about reads
        // the index the host already maintains instead of hitting the disk itself
        PluginSdk.Services.DirectoryIndexerService.EnumerateDirectoryFunc = EnumerateDirectoryAsync;

        // The same index's recency query. Distinct from enumerating a directory and sorting it, which is
        // what a plugin would otherwise have to do to the whole of Documents to find its newest file.
        PluginSdk.Services.RecentFilesService.GetRecentFilesFunc = GetRecentFilesAsync;

        // Trigger CoreDirectoryIndexManager singleton instantiation to bind SDK DirectoryIndexerService delegates
        _ = CoreDirectoryIndexManager.Instance;
    }

    // ClipboardTextHelper needs an STA apartment, so the read is handed to the UI thread; called from
    // there it just runs inline. With no running launcher to hand it to (a plugin hosted outside the
    // app) it is attempted on the calling thread, where a clipboard WPF cannot open reads as no text.
    private static string? ReadClipboardText()
    {
        string? ReadOnce() => ClipboardTextHelper.TryReadText(out var text) ? text : null;
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        return dispatcher == null ? ReadOnce() : dispatcher.Invoke(ReadOnce);
    }

    private static bool IsFavoritePath(string path)
    {
        var normalizedPath = FavoritePathResolver.NormalizeForComparison(path);
        return UserSettings.Load().Favorites.Any(favorite =>
            string.Equals(FavoritePathResolver.NormalizeForComparison(favorite.Path), normalizedPath, StringComparison.OrdinalIgnoreCase));
    }

    private static bool TryAddFavorite(PluginSdk.Models.FavoriteItem favorite)
    {
        var path = favorite.Path.Trim().Trim('"');
        if (string.IsNullOrWhiteSpace(path) || IsFavoritePath(path) || !FavoritePathResolver.IsPathAvailable(path))
            return false;

        var settings = UserSettings.Load();
        settings.Favorites.Add(new FavoriteItemSetting
        {
            Name = favorite.Name.Trim(),
            Path = path
        });
        settings.Save();
        return true;
    }

    private static async Task<IReadOnlyList<PluginSdk.Abstractions.ISearchResult>> GetRecentFilesAsync(
        IReadOnlyList<string> directories, int limit, int maxAgeMinutes, CancellationToken token)
    {
        var recent = await new Core.Services.Search.SearchService()
            .GetRecentFilesAsync(directories, limit, maxAgeMinutes, token).ConfigureAwait(false);

        return recent.Select(result => (PluginSdk.Abstractions.ISearchResult)new SimpleSearchResult
        {
            Name = result.Name,
            FullPath = result.Path,
            IsDir = result.IsDir,
            // The recency query carries Modified and nothing else, which is what the caller sorted by
            // and what a row shows as its "3 minutes ago".
            Metadata = result.Metadata,
        }).ToList();
    }

    private static async IAsyncEnumerable<PluginSdk.Abstractions.ISearchResult> EnumerateDirectoryAsync(
        string directoryPath, bool recursive, string filterPattern, int limit,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token)
    {
        await foreach (var result in CoreDirectoryIndexManager.Instance
            .EnumerateDirectoryAsync(directoryPath, recursive, filterPattern, limit, token).ConfigureAwait(false))
        {
            yield return new SimpleSearchResult
            {
                Name = result.Name,
                FullPath = result.Path,
                IsDir = result.IsDir,
                // Kept from the index rather than dropped: size/date are exactly what a plugin
                // enumerating a folder would otherwise re-stat every entry from disk to learn.
                Metadata = result.Metadata
            };
        }
    }
}
