# Everything search

Search the local Everything 1.5a index in Lertaro's Quick Search and in the **All** tab of Full Search. Search is off by default. Enabling it sends search terms to the selected local Everything instance. The plugin skips enabled Custom Commands and does not participate in inline folder searches.

## Setup

1. Run Everything 1.5a with an existing index. The plugin expects the matching SDK 3 library, `Everything3_x64.dll` or `Everything3_ARM64.dll`, in `%ProgramFiles%\Everything 1.5a\SDK\dll`. Lertaro does not bundle the SDK.
2. Open **Settings → Plugins → Everything → Configure → Search**. Choose **Unnamed** for the default instance or **1.5a** for the named alpha instance. Enable **Search with Everything** and apply.
3. Reopen **Configure → Everything** to see live drive letters and selected saved preferences. Try a filename or an Everything expression such as `ext:pdf report`. If no drives appear, check the selected instance and SDK. The plugin never retries a query on another instance.

Everything manages the index. The plugin leaves Lertaro's indexing settings and Everything compatibility server unchanged. To use just the Everything index for local files, disable overlapping drives and folders under **Settings → Index**. Overlapping sources can produce duplicates.

## Search behavior

- **Scope and limits** accepts one drive or absolute drive-based folder per line. An empty list searches all indexed drive letters. UNC and device paths are skipped, as are other users' profile directories. Quick Search defaults to 12 results and Full Search to 2,000.
- Lertaro's **Index rules** always apply exclusions. Optional priorities and pins reorder the returned candidates. Explicit `sort:` expressions keep Everything's order. Broad searches consider at most 1,000 candidates in Quick Search and 4,000 in Full Search, so a pin outside that window cannot move to the top.
- Quick Search respects Lertaro's file and folder triggers and uses its type order to break ties. Run-count sorting requires Lertaro history. Fuzzy matching retries an unsuccessful 3–32 character alphanumeric term as an abbreviation when enabled in both settings.
- **Follow Everything** uses saved case or path matching flags from the matching `%APPDATA%\Everything\Everything-1.5a.ini` profile. Missing preferences default to case-insensitive name matching. Change indexing and exclusion preferences in Everything. The plugin never writes the INI file.

## Development

The plugin uses the host's Core assembly to evaluate the same index rules as Lertaro. Run `dotnet test Tests/Plugins/Everything/Everything.csproj -c Release` from the repository root. The tests run without Everything or its SDK.
