using System.Runtime.InteropServices;
using System.Text.Json;

namespace Lertaro.Plugins.Arke;

// Each request has its own message-only reply window, including calls from background collectors.
internal sealed class ArkeApi(nint target) : NativeWindow
{
    private const int CopyData = 0x004A;
    private const int ArkeTag = 0x454B5241;
    private byte[]? _reply;

    [StructLayout(LayoutKind.Sequential)]
    private struct Payload
    {
        public nint Tag;
        public int Length;
        public nint Data;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    internal static extern nint FindWindow(string className, string? title);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint SendMessageTimeoutW(nint window, uint message, nint sender,
        ref Payload data, uint flags, uint timeout, out nint result);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int ChangeWindowMessageFilterEx(nint window, uint message, uint action, nint info);

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == CopyData && message.WParam == target && message.LParam != 0)
        {
            var data = Marshal.PtrToStructure<Payload>(message.LParam);
            if (data.Tag == ArkeTag && data.Length is > 0 and <= 16 * 1024 * 1024 && data.Data != 0)
            {
                _reply = new byte[data.Length];
                Marshal.Copy(data.Data, _reply, 0, data.Length);
                message.Result = 1;
                return;
            }
        }
        base.WndProc(ref message);
    }

    private static T? Ask<T>(nint hwnd, object request)
    {
        if (hwnd == 0) return default;
        var receiver = new ArkeApi(hwnd);
        receiver.CreateHandle(new CreateParams { Parent = new nint(-3) });
        try
        {
            // The elevated Hook can query an ordinary Arke. Allow its synchronous reply to this HWND.
            ChangeWindowMessageFilterEx(receiver.Handle, CopyData, 1, 0);
            var bytes = JsonSerializer.SerializeToUtf8Bytes(request);
            var pinned = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            try
            {
                var data = new Payload { Tag = ArkeTag, Length = bytes.Length, Data = pinned.AddrOfPinnedObject() };
                if (SendMessageTimeoutW(hwnd, CopyData, receiver.Handle, ref data, 2, 1000, out var result) == 0
                    || result == 0 || receiver._reply == null) return default;
            }
            finally { pinned.Free(); }
            return JsonSerializer.Deserialize<T>(receiver._reply, JsonSerializerOptions.Web);
        }
        catch (JsonException) { return default; }
        finally { receiver.DestroyHandle(); }
    }

    internal sealed record Location(string? Kind, string? Path);
    internal sealed record Pane(bool Active, Location? Location, string[]? Selection = null);
    internal sealed record Tab(bool Active, Pane[]? Panes);
    internal sealed record Window(string? Hwnd, Tab[]? Tabs);
    internal sealed record State(int V, Window[]? Windows);
    internal sealed record Command(string Id, string Name);
    private sealed record CommandList(int V, Command[]? Commands);
    private sealed record Ack(int V, bool Ok);

    internal static State? Read(nint hwnd, bool selection = false) =>
        Ask<State>(hwnd, new { v = 1, cmd = "state", selection });
    // Arke 0.15.2's "open" stores a backslash path as "C://Users//..." -- doubled separators its own
    // folder keys no longer match -- while the same path with forward slashes comes back as written.
    internal static bool Open(nint hwnd, string path, string[]? select = null) =>
        Ask<Ack>(hwnd, new { v = 1, cmd = "open", path = path.Replace('\\', '/'), select = select ?? [] }) is { V: 1, Ok: true };
    internal static Command[] Commands(nint hwnd) =>
        Ask<CommandList>(hwnd, new { v = 1, cmd = "commands" })?.Commands ?? [];
    internal static bool Run(nint hwnd, string id) =>
        Ask<Ack>(hwnd, new { v = 1, cmd = "run", id }) is { V: 1, Ok: true };
}
