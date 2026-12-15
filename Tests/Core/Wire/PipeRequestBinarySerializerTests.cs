using Lertaro.Core.Wire;

namespace Lertaro.Core.Tests.Wire;

[TestClass]
public sealed class PipeRequestBinarySerializerTests
{
    [TestMethod]
    public async Task WriteStringAsync_ThenReadStringAsync_RoundTrips()
    {
        using var stream = new MemoryStream();
        await PipeRequestBinarySerializer.WriteStringAsync(stream, "ping");
        stream.Position = 0;

        var result = await PipeRequestBinarySerializer.ReadStringAsync(stream);

        Assert.AreEqual("ping", result);
    }

    [TestMethod]
    public async Task WriteMessageAsync_SimpleMessage_RoundTripsId()
    {
        using var stream = new MemoryStream();
        var message = new IpcMessage { Id = IpcMessageId.Stop };
        await PipeRequestBinarySerializer.WriteMessageAsync(stream, message);
        stream.Position = 0;

        var result = await PipeRequestBinarySerializer.ReadMessageAsync(stream);

        Assert.AreEqual(IpcMessageId.Stop, result.Id);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task WriteMessageAsync_NavigateDialog_RoundTripsAllFields(bool restoreFocus)
    {
        using var stream = new MemoryStream();
        var message = new IpcMessage
        {
            Id = IpcMessageId.NavigateDialog,
            Hwnd = 0x1234ABCD,
            StringVal1 = @"C:\Users\test",
            BoolVal = restoreFocus
        };
        await PipeRequestBinarySerializer.WriteMessageAsync(stream, message);
        stream.Position = 0;

        var result = await PipeRequestBinarySerializer.ReadMessageAsync(stream);

        Assert.AreEqual(IpcMessageId.NavigateDialog, result.Id);
        Assert.AreEqual(0x1234ABCD, result.Hwnd);
        Assert.AreEqual(@"C:\Users\test", result.StringVal1);
        Assert.AreEqual(restoreFocus, result.BoolVal);
    }

    [TestMethod]
    [DataRow(IpcMessageId.MouseClick, 0L)]
    [DataRow(IpcMessageId.MouseMiddleClick, 0L)]
    [DataRow(IpcMessageId.MouseDoubleClick, 0x123456789L)]
    public async Task WriteMessageAsync_MouseMessage_RoundTripsCoordinates(IpcMessageId kind, long view)
    {
        using var stream = new MemoryStream();
        var message = new IpcMessage { Id = kind, MouseX = 100, MouseY = -50, Hwnd = view };
        await PipeRequestBinarySerializer.WriteMessageAsync(stream, message);
        stream.Position = 0;

        var result = await PipeRequestBinarySerializer.ReadMessageAsync(stream);

        Assert.AreEqual(100, result.MouseX);
        Assert.AreEqual(-50, result.MouseY);
        Assert.AreEqual(view, result.Hwnd);
    }

    [TestMethod]
    public async Task WriteMessageAsync_ExplorerActivated_RoundTripsAllFields()
    {
        using var stream = new MemoryStream();
        var message = new IpcMessage
        {
            Id = IpcMessageId.ExplorerActivated,
            Hwnd = 42,
            StringVal1 = "explorer.exe",
            StringVal2 = @"C:\Windows",
            IsDesktop = true
        };
        await PipeRequestBinarySerializer.WriteMessageAsync(stream, message);
        stream.Position = 0;

        var result = await PipeRequestBinarySerializer.ReadMessageAsync(stream);

        Assert.AreEqual(42, result.Hwnd);
        Assert.AreEqual("explorer.exe", result.StringVal1);
        Assert.AreEqual(@"C:\Windows", result.StringVal2);
        Assert.IsTrue(result.IsDesktop);
    }

    [TestMethod]
    public async Task WriteMessageAsync_PathCaptured_RoundTripsSourceFlags()
    {
        using var stream = new MemoryStream();
        await PipeRequestBinarySerializer.WriteMessageAsync(stream, new IpcMessage
        {
            Id = IpcMessageId.PathCaptured,
            StringVal1 = @"D:\Downloads",
            IsDesktop = false,
            IsDialog = true
        });
        stream.Position = 0;

        var result = await PipeRequestBinarySerializer.ReadMessageAsync(stream);

        Assert.AreEqual(@"D:\Downloads", result.StringVal1);
        Assert.IsFalse(result.IsDesktop);
        Assert.IsTrue(result.IsDialog);
    }

    [TestMethod]
    public async Task WriteMessageAsync_MultipleMessages_RoundTripInOrderOnSameStream()
    {
        using var stream = new MemoryStream();
        await PipeRequestBinarySerializer.WriteMessageAsync(stream, new IpcMessage { Id = IpcMessageId.KeyEnter });
        await PipeRequestBinarySerializer.WriteMessageAsync(stream, new IpcMessage { Id = IpcMessageId.KeyEscape });
        stream.Position = 0;

        var first = await PipeRequestBinarySerializer.ReadMessageAsync(stream);
        var second = await PipeRequestBinarySerializer.ReadMessageAsync(stream);

        Assert.AreEqual(IpcMessageId.KeyEnter, first.Id);
        Assert.AreEqual(IpcMessageId.KeyEscape, second.Id);
    }

    [TestMethod]
    public async Task ReadMessageAsync_VersionThreeIsRejectedBeforeReadingPayload()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(0x51504C53); // SLPQ
        writer.Write(3);
        stream.Position = 0;

        var error = await Assert.ThrowsExactlyAsync<InvalidDataException>(
            () => PipeRequestBinarySerializer.ReadMessageAsync(stream));
        Assert.AreEqual("Unsupported pipe request version: 3.", error.Message);
    }

    [TestMethod]
    public async Task ReadMessageAsync_CorruptedMagicHeader_ThrowsInvalidDataException()
    {
        using var stream = new MemoryStream(new byte[] { 0, 0, 0, 0, 0, 0, 0, 0 });

        await Assert.ThrowsExactlyAsync<InvalidDataException>(
            () => PipeRequestBinarySerializer.ReadMessageAsync(stream));
    }

    [TestMethod]
    public async Task WriteMessageAsync_QuickPanelHotkey_RoundTripsId()
    {
        // An id the writer's switch does not name is written as a bare header and read back as one, so a
        // message added without its serializer arm still round-trips its Id and only loses its payload.
        // This one carries none, which is exactly why the omission would be invisible: it would look
        // like it worked. Pinned here so the arm cannot be dropped later, when the message may not be
        // empty any more.
        using var stream = new MemoryStream();
        await PipeRequestBinarySerializer.WriteMessageAsync(
            stream, new IpcMessage { Id = IpcMessageId.QuickPanelHotkey });
        stream.Position = 0;

        var result = await PipeRequestBinarySerializer.ReadMessageAsync(stream);

        Assert.AreEqual(IpcMessageId.QuickPanelHotkey, result.Id);
    }

    [TestMethod]
    public async Task WriteMessageAsync_QuickNavigationHotkey_RoundTripsId()
    {
        using var stream = new MemoryStream();
        await PipeRequestBinarySerializer.WriteMessageAsync(
            stream, new IpcMessage { Id = IpcMessageId.QuickNavigationHotkey });
        stream.Position = 0;

        var result = await PipeRequestBinarySerializer.ReadMessageAsync(stream);

        Assert.AreEqual(IpcMessageId.QuickNavigationHotkey, result.Id);
    }

    [TestMethod]
    public async Task WriteMessageAsync_RequestOpenedFolders_RoundTripsId()
    {
        using var stream = new MemoryStream();
        await PipeRequestBinarySerializer.WriteMessageAsync(
            stream, new IpcMessage { Id = IpcMessageId.RequestOpenedFolders });
        stream.Position = 0;

        var result = await PipeRequestBinarySerializer.ReadMessageAsync(stream);

        Assert.AreEqual(IpcMessageId.RequestOpenedFolders, result.Id);
    }

    [TestMethod]
    public async Task WriteMessageAsync_OpenedFolders_RoundTripsPathsAndWindowHandles()
    {
        using var stream = new MemoryStream();
        await PipeRequestBinarySerializer.WriteMessageAsync(stream, new IpcMessage
        {
            Id = IpcMessageId.OpenedFoldersCaptured,
            StringList = new[] { @"D:\Projects", @"C:\Work" },
            HwndList = new long[] { 0x1000, 0x2000 }
        });
        stream.Position = 0;

        var result = await PipeRequestBinarySerializer.ReadMessageAsync(stream);

        CollectionAssert.AreEqual(new[] { @"D:\Projects", @"C:\Work" }, result.StringList!.ToArray());
        CollectionAssert.AreEqual(new long[] { 0x1000, 0x2000 }, result.HwndList!.ToArray());
    }

    [TestMethod]
    public async Task WriteMessageAsync_RearmHooks_RoundTripsId()
    {
        // Same trap as QuickPanelHotkey above: a payload-less id round-trips even when the switches never
        // name it, so the arms have to be pinned while the message is still empty.
        using var stream = new MemoryStream();
        await PipeRequestBinarySerializer.WriteMessageAsync(
            stream, new IpcMessage { Id = IpcMessageId.RearmHooks });
        stream.Position = 0;

        var result = await PipeRequestBinarySerializer.ReadMessageAsync(stream);

        Assert.AreEqual(IpcMessageId.RearmHooks, result.Id);
    }

    // The Hook asks the App to run a tool (it cannot do so itself while elevated) and the App reports back
    // which output file it filled, so both directions have to survive the pipe intact.
    [TestMethod]
    public async Task WriteMessageAsync_RunTool_RoundTripsOutputAndTool()
    {
        using var stream = new MemoryStream();
        await PipeRequestBinarySerializer.WriteMessageAsync(stream, new IpcMessage
        {
            Id = IpcMessageId.RunTool,
            StringVal1 = @"C:\Users\testuser\AppData\Local\Temp\lertaro-dopusrt-1a2b.xml",
            StringVal2 = @"C:\Program Files\GPSoftware\Directory Opus\dopusrt.exe"
        });
        stream.Position = 0;

        var result = await PipeRequestBinarySerializer.ReadMessageAsync(stream);

        Assert.AreEqual(IpcMessageId.RunTool, result.Id);
        Assert.AreEqual(@"C:\Users\testuser\AppData\Local\Temp\lertaro-dopusrt-1a2b.xml", result.StringVal1);
        Assert.AreEqual(@"C:\Program Files\GPSoftware\Directory Opus\dopusrt.exe", result.StringVal2);
    }

    [TestMethod]
    public async Task WriteMessageAsync_ToolResult_RoundTripsOutcome()
    {
        using var stream = new MemoryStream();
        await PipeRequestBinarySerializer.WriteMessageAsync(stream, new IpcMessage
        {
            Id = IpcMessageId.ToolResult,
            StringVal1 = @"C:\Users\testuser\AppData\Local\Temp\lertaro-dopusrt-1a2b.xml",
            BoolVal = true,
            IntVal = 4242
        });
        stream.Position = 0;

        var result = await PipeRequestBinarySerializer.ReadMessageAsync(stream);

        Assert.AreEqual(IpcMessageId.ToolResult, result.Id);
        Assert.AreEqual(@"C:\Users\testuser\AppData\Local\Temp\lertaro-dopusrt-1a2b.xml", result.StringVal1);
        Assert.IsTrue(result.BoolVal);
        Assert.AreEqual(4242, result.IntVal);
    }
}
