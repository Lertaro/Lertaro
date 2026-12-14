using System.IO;
using System.Windows.Media.Imaging;
using DataFormats = System.Windows.DataFormats;
using IDataObject = System.Windows.IDataObject;

namespace Lertaro.App.Helpers;

internal static class ClipboardImageHelper
{
    // Ask for the original format before allowing WPF to synthesize a bitmap.
    private static readonly string[] ImageFormats =
    [
        "GIF", "image/gif", "WebP", "image/webp", "JPEG", "JFIF", "image/jpeg", "image/jpg",
        "PNG", "image/png", "TIFF", "image/tiff", "BMP", "image/bmp"
    ];

    internal static (string Extension, byte[] Data)? Read(IDataObject data)
    {
        var formats = data.GetFormats(false);
        foreach (var candidate in ImageFormats)
        {
            var format = Array.Find(formats, f => string.Equals(f, candidate, StringComparison.OrdinalIgnoreCase));
            if (format == null) continue;
            try
            {
                // Snapshot once. Every recipient and retry opens its own stream over these bytes.
                var bytes = data.GetData(format, false) switch
                {
                    MemoryStream stream => stream.ToArray(),
                    byte[] buffer => buffer.ToArray(),
                    _ => null
                };
                if (bytes != null && Extension(bytes) is { } extension)
                    return (extension, bytes);
            }
            catch (System.Runtime.InteropServices.COMException) { } // A delayed format may fail independently.
        }

        if (data.GetData(DataFormats.Bitmap, true) is not BitmapSource bitmap) return null;
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var png = new MemoryStream();
        encoder.Save(png);
        return (".png", png.ToArray());
    }

    private static string? Extension(ReadOnlySpan<byte> bytes)
    {
        if (bytes is [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a, ..]) return ".png";
        if (bytes is [0xff, 0xd8, 0xff, ..]) return ".jpg";
        if (bytes.StartsWith("GIF87a"u8) || bytes.StartsWith("GIF89a"u8)) return ".gif";
        if (bytes.StartsWith("RIFF"u8) && bytes.Length >= 12 && bytes[8..12].SequenceEqual("WEBP"u8)) return ".webp";
        if (bytes.StartsWith("BM"u8)) return ".bmp";
        if (bytes.StartsWith("II*\0"u8) || bytes.StartsWith("MM\0*"u8)) return ".tif";
        return null;
    }
}
