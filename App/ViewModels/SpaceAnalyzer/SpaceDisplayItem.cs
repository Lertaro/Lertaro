using Lertaro.Core.IndexV2.Space;

namespace Lertaro.App.ViewModels.SpaceAnalyzer;

internal sealed class SpaceDisplayItem
{
    public required SpaceIndexEntry Entry { get; init; }
    public string Path => Entry.Path;
    public string Name => Entry.Name;
    public long Size => Entry.Size;
    public bool IsDirectory => Entry.IsDirectory;
    public bool IsHardLinkDuplicate => Entry.IsHardLinkDuplicate;
    public double RelativePercentage { get; init; }
    public string DisplaySize => SpaceSizeFormatter.Format(Size, Entry.IsPartial);
    public string ToolTipText => $"{Name}{Environment.NewLine}{DisplaySize}";
}

internal static class SpaceSizeFormatter
{
    private static readonly string[] Units = ["B", "KB", "MB", "GB", "TB", "PB"];

    public static string Format(long bytes, bool partial)
        => !partial ? Format(bytes) : bytes == 0 ? "—" : $"≥ {Format(bytes)}";

    public static string Format(long bytes)
    {
        var value = Math.Max(0, bytes);
        var scaled = (double)value;
        var unit = 0;
        while (scaled >= 1024 && unit < Units.Length - 1)
        {
            scaled /= 1024;
            unit++;
        }
        return unit == 0 ? $"{value} {Units[unit]}" : $"{scaled:0.##} {Units[unit]}";
    }

    public static double RelativePercentage(long bytes, long totalBytes)
        => totalBytes <= 0 ? 0 : Math.Clamp((double)Math.Max(0, bytes) / totalBytes * 100, 0, 100);
}
