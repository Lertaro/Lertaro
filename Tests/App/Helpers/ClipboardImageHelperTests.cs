using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Lertaro.App.Helpers;

namespace Lertaro.App.Tests.Helpers;

[TestClass]
public sealed class ClipboardImageHelperTests
{
    [STATestMethod]
    [DataRow("PNG", ".png", "89504E470D0A1A0A")]
    [DataRow("image/jpeg", ".jpg", "FFD8FFE0")]
    [DataRow("GIF", ".gif", "474946383961")]
    [DataRow("image/webp", ".webp", "524946460400000057454250")]
    public void Read_PreservesEncodedStreamEvenWithBitmapFallback(string format, string extension, string header)
    {
        var data = new DataObject();
        data.SetImage(new WriteableBitmap(2, 3, 96, 96, PixelFormats.Bgra32, null));
        var bytes = Convert.FromHexString(header);
        using var stream = new MemoryStream(bytes);
        stream.Position = stream.Length;
        data.SetData(format, stream, false);

        var image = ClipboardImageHelper.Read(data)!.Value;
        bytes[0] = 0;
        Assert.AreEqual(extension, image.Extension);
        CollectionAssert.AreEqual(Convert.FromHexString(header), image.Data);
    }

    [STATestMethod]
    public void Read_UnsupportedEncodedDataFallsBackToPngInMemory()
    {
        var data = new DataObject();
        data.SetData("PNG", new byte[] { 0, 1 }, false);
        data.SetImage(new WriteableBitmap(4, 2, 96, 96, PixelFormats.Bgra32, null));

        var image = ClipboardImageHelper.Read(data)!.Value;
        Assert.AreEqual(".png", image.Extension);
        using var stream = new MemoryStream(image.Data);
        var frame = new PngBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.Single();
        Assert.AreEqual(4, frame.PixelWidth);
        Assert.AreEqual(2, frame.PixelHeight);
    }

    [STATestMethod]
    public void Read_TextDoesNotBecomeAFile()
    {
        var data = new DataObject();
        data.SetText("example.png");
        Assert.IsNull(ClipboardImageHelper.Read(data));
    }
}
