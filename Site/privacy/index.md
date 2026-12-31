# Privacy Policy

Last updated: December 31, 2026

This Privacy Policy explains how the Lertaro project ("Lertaro", "we", "us") handles information when you use the Lertaro desktop application for Windows, its bundled components and plugins, and the optional `get_dump_full` diagnostic tool. It applies to every distribution form (installer, portable, Scoop, and WinGet), every supported language, and every component: the desktop app, the background indexing service, the hook helper process, and the `lff` command-line tool.

This policy is published at <https://lertaro.github.io/privacy/>. Questions or privacy requests can be raised through the public issue tracker at <https://github.com/Lertaro/Lertaro/issues>; please do not include sensitive personal information in a public issue.

## 1. Summary

- Lertaro has no user accounts, no telemetry, no analytics, no advertising, and no cloud synchronization. We do not operate a server that receives your search queries, file index, history, favorites, workspaces, or document content.
- Indexes, history, favorites, workspaces, caches, settings, logs, and plugin data are stored on your device. For the portable edition they are stored in the `Data` folder beside the executable. They leave your device only when you choose to share them or use a feature that sends specific input to a third party.
- Network connections happen only for update checks (enabled by default and can be turned off), online features you invoke (web search suggestions, translation, Flow Launcher plugin catalog and downloads), links opened in your browser, and LocalSend on your local network (disabled by default).
- The `get_dump_full` diagnostic tool is a separate program that you run manually. It collects diagnostic data locally only after you confirm, never uploads anything by itself, and its bundle is shared only if you choose to send it. See [section 4](#_4-diagnostic-tool-get-dump-full).

## 2. Data stored on your device

### 2.1 Filename index and file metadata

- **What is indexed:** file and folder names, full paths, directory structure, sizes, timestamps, volume and file identifiers, USN Journal metadata, and generated search aliases (for example pinyin and accent variants of names). The filename index does not store file contents.
- **Scope:** local drives you enable (NTFS / ReFS through the MFT and USN Change Journal, FAT32 / exFAT through filesystem watchers), plus network shares (SMB / NAS), WSL distributions, and standalone folders that you add. Network, WSL, and standalone-folder indexes are built by scheduled polling or on demand.
- **Exclusions:** exclusion rules hide matching items from search results and stop network, WSL, and standalone-folder walks from descending into excluded paths. An enabled local volume is still walked in full, so an exclusion hides results instead of skipping the scan.
- **Storage:** local-drive index snapshots are stored in the machine data directory (`%ProgramData%\Lertaro\indexes` for the installer; `Data\Machine\indexes` for the portable edition). Network, WSL, and standalone-folder caches are stored in the user data directory (`%LocalAppData%\Lertaro\indexes`; portable `Data\Users\<SID hash>\indexes`). Snapshots persist across restarts to speed up startup; the live index is held in memory by the background service.

### 2.2 Document content index (Content Search plugin)

- Content indexing does not scan anything until you add at least one monitored folder in the plugin configuration.
- The plugin extracts text from files in monitored folders whose extensions match the configured list (default: `txt`, `md`, `pdf`, `docx`, `docm`, `pptx`, `pptm`, `xlsx`, `xlsm`, `csv`), including searchable page text and fillable-form values from PDF files. It respects the per-file size limit (default 10 MB), the index size cap (default 5120 MB; `0` means unlimited), and your excluded-path patterns.
- Extracted text and metadata (path, size, modification time, content hash, indexing status, and missing-file counter) are stored in a local SQLite full-text database at `<UserData>\ContentIndex\content_index.db` (portable: `Data\Users\<SID hash>\ContentIndex\content_index.db`).
- Extracted text stays on disk until the source file changes or is removed (missing entries are pruned after repeated missed scans), you use **Clear Index** or **Rebuild Index**, or you delete the data directory.

### 2.3 History and learned associations

- **Search history** (`search-history.json`): the path of each file, folder, or application opened from search, the search keyword used, the timestamp, the open count, and a ranking score. The score decays with a 90-day half-life for ranking, but records do not expire automatically. Each keyword keeps up to 20 recent targets.
- **Query associations** (`search-query-associations.json`): query-to-path associations learned after the same normalized query opens a result at least three times, with timestamp and count.
- **Keyword history** (`keyword-history.txt`): queries you execute or use to open the full window, with counts, up to 2000 entries.
- **Dialog folder history** (`dialog-folder-history.json`): recently browsed folders per file-dialog program, up to 10 per program (the default display limit is 5).
- Search history, keyword history, and dialog folder history have their own switches in Settings. Disabling a switch prevents new entries, while existing entries may still have their counts updated for cleanup and ranking as described in the user manual. You can delete individual entries, clear entries below a usage threshold, or clear all entries.

### 2.4 Favorites, workspaces, quick launch, settings, and backups

- `user-settings.json` stores favorites (display name, local path or URL, optional hotkey), Quick Panel workspaces (names, folder sources, process bindings, filters, display preferences), Quick Launch items, LocalSend settings (device alias, port, download folder, optional receive PIN, device fingerprint, show token), update preferences and optional GitHub / GitLab tokens, index scopes and rules, hotkeys, language and theme, plugin enablement, and history switches.
- `plugin-settings.json` stores plugin configuration, such as web search engines and custom URL templates, the translation trigger, content-search folders, extensions, limits and exclusions, browser profile paths and blacklists, and Flow Launcher bridge settings.
- `machine-settings.json` stores enabled local drives and the service log level.
- Plugin data is stored under the user data directory: Calendar reminders (`Calendar\reminders.json`), Flow Launcher bridge data (`FlowData\Settings`, `FlowData\Caches`, `FlowData\Plugins`, and embedded Python / Node.js runtimes), and any files a plugin creates there.
- Settings files keep up to five rotated backups (`.bak.1` to `.bak.5`), and some data stores keep a `.bak` copy. Older or legacy rotation files may also remain.
- Update tokens are encrypted in the settings file with a key built into the application. This avoids plain-text storage but is not a hardware-backed secret store, so do not reuse a token that you also use for other sensitive accounts.
- A settings export ZIP (`lertaro-settings.zip`) is created only when you request it and is saved where you choose. It contains your settings, plugin settings, Calendar and Flow settings, and Flow plugin files only if you explicitly include them. It is not encrypted.

### 2.5 Logs and diagnostic artifacts

- Lertaro writes `app.log` and `hook.log` in the user data `logs` folder and `service.log` in the machine data `logs` folder. Each log file is capped at about 1 MiB and is truncated on rollover or restart. Logs can contain timestamps, file paths, window or process names, search queries at Debug level, executed action arguments, error messages, update URLs, plugin messages, and LocalSend device alias, fingerprint, peer addresses, or received file paths. Logs are never uploaded automatically. You can view, filter, and clear them in **Settings → Service Status**, and change the log level in **Settings → General**.
- `%TEMP%\Lertaro\repair.log` may be written when the app repairs data-directory permissions. `update-result.json` next to the installation records the verdict of the last update attempt, and an `update-relaunch` marker in the shared data directory coordinates restarting after an update.
- **Export this page's ranking details** is a user-initiated action that writes one plaintext text file containing the query, displayed result names, and paths. Nothing is logged in the background for that feature.

### 2.6 Network-share and folder cache

- Network share, WSL, and standalone-folder indexes are cached as `.idx` files under the user data `indexes` folder, keyed by a SHA-256 hash of the UNC path (or a drive-letter fallback). They contain names, paths, tree structure, and metadata. Removing the drive, share, or folder, rebuilding its index, or deleting the data directory removes the cache.

### 2.7 LocalSend data (disabled by default)

- LocalSend is off until you enable it in **Settings → LocalSend**. When enabled, Lertaro stores a device alias (defaults to your computer name and is editable), a random device fingerprint, a self-signed TLS certificate and private key (`localsend.pfx` in the user data directory), and the LocalSend settings (including any optional receive PIN and show token) in `user-settings.json`.
- Device discovery data and transfer sessions are kept in memory. Received files are written to the configured save folder (default: your Downloads folder) and remain there until you delete them. LocalSend uses only your local network and does not contact Lertaro servers or the internet.

### 2.8 Browser data, clipboard, and other local reads

- The **Browser Bookmarks & History** plugin reads the browser profile folders you configure (defaults: the standard Edge, Chrome, and Firefox locations) in read-only mode. Bookmarks, history, and favicons are cached in memory only and are not copied into Lertaro's own storage. You can change profile paths, set a blacklist, turn bookmark or history indexing off, or disable the plugin.
- Other built-in plugins read local data needed for their features, such as file-manager configuration and favorites, running processes and window titles, installed application paths, audio devices, and calendar reminders. Previews and thumbnails read the selected file on demand, and the optional QuickLook bridge hands the file path to the QuickLook application.
- Clipboard auto-fill is off by default. When enabled, text currently on the clipboard is read when the Quick Search window opens and used as the search query. That feature does not store the clipboard separately, but an executed query may enter keyword history, and online features may send it as described in [section 3](#_3-network-features-and-third-party-processors).

### 2.9 Where data is stored

- **Installer:** per-user data in `%LocalAppData%\Lertaro`; machine-wide data in `%ProgramData%\Lertaro` (written by the background service).
- **Portable:** per-user data in `Data\Users\<SID hash>` and machine-wide data in `Data\Machine` beside the executable. A portable copy without a `Data` folder may reuse existing installed data directories for compatibility.
- The user data directory can be relocated to another local fixed disk with a junction or symlink. Links inside the data root are refused. Uninstalling Lertaro removes the program, service, startup entry, URI registration, and PATH entry, but does not delete the data directories; delete them manually for complete removal.

## 3. Network features and third-party processors

Lertaro sends no telemetry, analytics, advertising identifiers, or crash reports. The features below are the only ones that connect to the network. Where a third party receives a request, it also receives standard network information such as your IP address, request time, and HTTP headers, and its own privacy policy applies.

### 3.1 Update checks and updates

- Update checks are enabled by default (`Check for Updates on Startup`). You can turn them off in **Settings → General → System**, and you can also check manually in **Settings → About**.
- A check sends HTTPS GET requests to `https://api.github.com/repos/Lertaro/Lertaro/releases/latest` and, only when you have configured a GitLab token, to `https://gitlab.com/api/v4/projects/Mikachu2333%2Flertaro/releases/permalink/latest`. The request carries the User-Agent `Lertaro/1.0.0`. If you configured an optional GitHub or GitLab token, it is sent only to the original host and never to a download mirror.
- When a newer version is available, Lertaro downloads the portable ZIP and its detached signature (`.sig`) from the release assets. GitHub downloads may first try up to three mirror prefixes you configure. The package is staged in `%TEMP%\LertaroUpdate-<random>`, verified against an embedded ECDSA P-256 public key by both the app and the elevated service, and then installed. The staging folder is deleted afterwards.
- Silent in-place updates are off by default (`Silent In-Place Updates`). When you enable them and the app runs as an administrator with the service installed at the current path, a newer release is downloaded and installed without a prompt. Otherwise Lertaro notifies you and lets you update from the About page or open the GitHub Releases page in your browser.
- Lertaro sends no installation ID, machine ID, or usage data with update requests.

### 3.2 Web Search plugin

- Web search runs only when you type a configured trigger keyword and a query. For the built-in engines (Baidu, Google, Bing, GitHub, Wikipedia, YouTube), Lertaro waits about 200 ms after typing stops and sends the query to that engine's suggestion endpoint (GitHub has no suggestion endpoint). Suggestions are cached in memory only.
- Pressing Enter opens the search URL in your default browser. The search engine and browser then receive the query under their own policies. Custom search sources use the URL templates you configure. You can edit or remove engines, or disable the plugin.

### 3.3 Translator plugin

- Translation runs only when you type the configured trigger (`tr` by default) followed by text. After a short debounce of about 150 ms, the text (as a JSON array) and the target language are sent over HTTPS POST to Microsoft's Edge translation endpoint at `https://edge.microsoft.com/translate/translatetext` (`isEnterpriseClient=false`, `to=<language>`). The request includes a browser-like User-Agent and your IP address.
- Because requests are debounced while you type, partial text may be sent as you continue typing. Translations and failures are cached in memory only (up to 256 entries) and are not written to disk. Disable the plugin or change its trigger if you do not want text sent to this service.

### 3.4 Flow Launcher Bridge (community plugins)

- The online Flow Launcher catalog is fetched only when you use the `flow` install, update, or online list commands. Lertaro downloads the community plugin manifest from jsDelivr CDNs or `raw.githubusercontent.com` (`Flow-Launcher/Flow.Launcher.PluginsManifest`).
- Installing or updating a plugin downloads the plugin ZIP from the address listed in that manifest (a third-party host) into a temporary folder, extracts it under `FlowData\Plugins`, and removes the temporary files.
- To run Python or Node.js plugins, the bridge may download an embedded Python 3.12.7 runtime from `python.org`, a Node.js v20.18.0 runtime from `nodejs.org`, and `get-pip.py` from `bootstrap.pypa.io`, then run `pip` or `npm` to install the plugin's dependencies from public package registries into `FlowData`. Those hosts receive your IP address and request headers.
- Flow Launcher plugins are third-party code that runs on your device and may read files or use the network according to their own behavior. They are not covered by this policy. You can uninstall a plugin with `flow uninstall` and disable the bridge or individual plugins. Downloaded plugins and runtimes remain under `FlowData` until you delete them.

### 3.5 LocalSend (local network only)

- LocalSend is disabled by default. When enabled, Lertaro announces itself and listens on the local network: UDP multicast on `224.0.0.167` and `ff12::fd3a:e420`, and an HTTP/HTTPS listener on TCP port 53317 (falling back to nearby or dynamic ports if busy). If UDP discovery is blocked, it may probe addresses on the local subnet over HTTP to find devices.
- Other devices on the same local network can see your device alias, fingerprint, IP address, port, and protocol, and can receive the files or text you send. HTTPS is on by default using a self-signed certificate; an optional receive PIN can require approval before incoming transfers are accepted. LocalSend does not use the internet or Lertaro servers.

### 3.6 Links, external programs, and third-party plugins

- Opening search results, favorite URLs, website, release, or donation links, custom commands and actions, the QuickLook bridge, file-manager integrations, or your default browser hands the relevant URL, file path, or content to an external program or website that you chose. Their privacy practices apply.
- Bundled native plugins are part of Lertaro and are covered by this policy. Flow Launcher community plugins and any plugin files you add manually are third-party software and are not covered by this policy.

## 4. Diagnostic tool (`get_dump_full`)

The `get_dump_full` tool is a separate, MIT-licensed utility distributed from <https://github.com/Lertaro/get_dmp_full>. It is not required for Lertaro and is never started automatically. You download and run `get_dump_full.exe` yourself, approve the Windows administrator prompt (needed to read service logs and capture process memory), and confirm the on-screen prompt before it reads or writes anything.

### 4.1 What it collects

The tool builds a ZIP bundle in your current working directory (by default `<timestamp>-<pid>.zip` beside the executable, or the path you pass with `--zip`) and leaves an uncompressed copy in `%TEMP%\get_dump_full\<timestamp>-<pid>\`. Depending on your answers, the bundle can contain:

- **Lertaro logs and ranking records:** `app.log`, `hook.log`, `service.log`, and search-ranking diagnostic records when present (for example `ranking-events*.jsonl`).
- **System, hardware, and software details:** output from the bundled `fastfetch` tool, which can include your Windows username, computer name, OS build, hardware, locale, installed packages, and runtimes.
- **Account and permission details:** `whoami` user, group, and privilege information, UAC registry policy values, `icacls` permission listings for Lertaro installation and data directories (which can include account names, SIDs, and paths), and installed .NET Framework, .NET runtime, and SDK versions.
- **Crash evidence (unless you choose ranking mode or `--no-dump`):** Lertaro-related Application and System event log entries from the last 24 hours, Windows Error Reporting archives and queues for Lertaro executables (such as `Report.wer`, which can contain paths, usernames, and stack traces), existing Lertaro crash dumps, and a new ProcDump memory dump of running Lertaro processes. A mini dump is captured by default; a full memory dump is captured only when you choose it and confirm the warning. Memory dumps can contain private text, document content, search data, clipboard contents, file paths, and sign-in tokens.
- **Settings files only if you choose Yes at the settings prompt (default No):** `user-settings.json`, `plugin-settings.json`, `machine-settings.json`, and their backups, rotations, and older versions, for the installed copy and every running portable copy (including each account folder under `Data\Users`). These files can contain folder paths, favorites, workspaces, search rules, plugin configuration, a LocalSend receive PIN, and encrypted update tokens.
- **Collection records:** `manifest.json` lists the files in the bundle, and `run.log` records collection errors and may contain paths.

Outside the logs and memory dumps, the collector does not copy Lertaro's filename index caches, content-search database, history files, or browser bookmark/history databases.

> [!WARNING]
> Even when you decline settings, logs and system reports can reveal your Windows username and file paths, and memory dumps can contain sensitive text and tokens. Treat every diagnostic bundle as sensitive, review `manifest.json`, and share it only with someone you trust.

### 4.2 Sharing and transfer

- The tool never uploads anything and does not go online by itself. After creating the ZIP it opens the containing folder and asks whether to open the transfer website `https://app.dashbeam.net` in your default browser.
- If you choose Yes, you must manually drag the ZIP onto the website and send the developer the one-time transfer ticket shown by that page. Dashbeam is a third-party service with its own terms and privacy policy. The developer receives only the bundle and ticket you choose to send.
- The ZIP stays on your computer, and the uncompressed copy stays in `%TEMP%\get_dump_full`, until you delete them. You can cancel at any prompt, choose No for settings, choose ranking mode or `--no-dump` to skip memory dumps, and delete both outputs when they are no longer needed.

## 5. Retention and deletion

Lertaro does not store your data on any server we operate, so retention is controlled entirely on your device.

- **Index snapshots and caches:** kept until you remove the drive, share, or folder (removing it deletes its cache), rebuild the index, or delete the data directory. Local-drive snapshots are rewritten as the index changes.
- **Content index:** updated as monitored files change or disappear; missing entries are removed after repeated missed scans. It stays until you use **Clear Index** or **Rebuild Index**, disable and clear the plugin data, or delete the data directory.
- **History, favorites, workspaces, settings, and logs:** kept until you delete or clear them, until rotation replaces old backups, or until you delete the files. Logs are truncated when they reach about 1 MiB or when the process restarts. LocalSend received files, exported ranking details, exported settings ZIPs, and Flow plugins or runtimes stay until you delete them.
- **Diagnostic bundles:** the ZIP and the `%TEMP%\get_dump_full` copy stay until you delete them.
- **Uninstalling:** removes the program, service, startup entry, URI registration, and PATH entry, but leaves `%LocalAppData%\Lertaro`, `%ProgramData%\Lertaro` (or the portable `Data` folder) in place. Delete those folders manually, and also remove `%TEMP%\LertaroUpdate-*`, `%TEMP%\get_dump_full`, and any exported files you no longer need.

## 6. Security

- Local data is protected by your Windows account and NTFS permissions. The indexing service runs as `LocalSystem`, the desktop app runs as a standard user, and the hook helper runs as a standard user by default. The optional elevated hook is off by default.
- The data directory refuses links below its root and refuses relocation to a non-local or removable volume. Update packages are verified against an embedded ECDSA P-256 public key by both the app and the elevated service before extraction, and the staging directory uses a random per-run name.
- LocalSend uses TLS with a self-signed certificate by default, supports an optional receive PIN, and can verify SHA-256 checksums. Update tokens are encrypted with an application-embedded key rather than a Windows credential store.
- No method of storage or transmission is completely secure. Protect your Windows account and data directory, and review any diagnostic bundle or ranking export before sharing it.

## 7. Your controls

- **Indexing:** enable or disable drives in **Settings → Index → Local Drives**, remove network drives, WSL distributions, or folders to delete their caches, rebuild an index, and edit exclusion rules.
- **Content search:** leave monitored folders empty to avoid content indexing, change extensions, size limits, and exclusions, or use **Clear Index** / **Rebuild Index** in the plugin configuration.
- **History:** use the switches in **Settings → History** and **Settings → General**, delete individual entries, clear entries with at most N uses, or clear all. Dialog folder history has its own switch.
- **Favorites, workspaces, quick launch, and reminders:** edit, delete, or clear them in their settings pages or in the panel itself.
- **Logs and exports:** view, filter, and clear logs in **Settings → Service Status**, lower the log level, and delete exported ranking or settings files.
- **Network features:** turn off update checks or silent updates, disable the Web Search, Translator, Flow Launcher Bridge, Browser Bookmarks & History, or LocalSend plugins, edit search engines and triggers, and decline the transfer-site prompt in the diagnostic tool.
- **Complete local removal:** close Lertaro, uninstall it (run `portable-cleanup.bat` first for the portable edition), then delete the data folders and temporary artifacts listed in [section 5](#_5-retention-and-deletion).

## 8. Changes to this policy

We may update this policy when features or data practices change. The updated version will be published at this URL with a new "Last updated" date. Because Lertaro is open source, the documentation history is also visible in the repository.

## 9. Contact

For questions about this policy or the product's data practices, open an issue at <https://github.com/Lertaro/Lertaro/issues> (or <https://github.com/Lertaro/get_dmp_full/issues> for the diagnostic tool). Do not post personal data, tokens, or diagnostic bundles in a public issue.
