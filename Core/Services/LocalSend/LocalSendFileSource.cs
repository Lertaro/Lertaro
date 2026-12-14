namespace Lertaro.Core.Services.LocalSend;

// The progress list and the upload must use the same relative names and file indices.
internal sealed class LocalSendFileSource
{
    private LocalSendFileSource(string name, FileInfo file) => (Name, File) = (name, file);
    internal LocalSendFileSource(string name, byte[] bytes) => (Name, Bytes) = (name, bytes);

    internal string Name { get; }
    internal FileInfo? File { get; }
    internal byte[]? Bytes { get; }
    internal long Size => Bytes?.LongLength ?? File!.Length;
    internal Stream OpenRead() => Bytes == null ? File!.OpenRead() : new MemoryStream(Bytes, writable: false);

    internal static IEnumerable<LocalSendFileSource> Expand(string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (System.IO.File.Exists(path))
        {
            yield return new(Path.GetFileName(path), new FileInfo(path));
            yield break;
        }
        if (!Directory.Exists(path))
            throw new FileNotFoundException("Selected file or directory is unavailable.", path);

        var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var parent = Path.GetDirectoryName(folder) ?? folder;
        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            token.ThrowIfCancellationRequested();
            yield return new(Path.GetRelativePath(parent, file).Replace('\\', '/'), new FileInfo(file));
        }
    }
}
