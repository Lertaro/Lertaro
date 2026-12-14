using Lertaro.Core.Services.LocalSend;

namespace Lertaro.App.ViewModels.LocalSend;

/// <summary>
/// A file, directory or clipboard image collected in the first step of LocalSendSendWindow.
/// </summary>
public sealed class LocalSendCollectedItem
{
    public LocalSendCollectedItem(string path, bool isFolder)
    {
        Path = path;
        IsFolder = isFolder;
    }

    internal byte[]? ImageBytes { get; init; }

    internal IEnumerable<LocalSendFileSource> Expand(CancellationToken token) => ImageBytes is { } bytes
        ? [new LocalSendFileSource(DisplayName, bytes)]
        : LocalSendFileSource.Expand(Path, token);

    public string Path { get; }
    public bool IsFolder { get; }
    public string DisplayName => System.IO.Path.GetFileName(Path) is { Length: > 0 } name ? name : Path;
}
