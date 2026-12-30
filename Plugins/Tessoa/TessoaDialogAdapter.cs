using System.IO;
using Lertaro.PluginSdk.Abstractions.Plugins.WindowAdapters;

namespace Lertaro.Plugins.Tessoa;

/// <summary>
/// Adapts tessoa's file dialog, the window tessoa shows in place of the system Open and Save As
/// dialogs. It is recognized by its window class <c>tessoa.picker</c> and is a navigation target,
/// never a source of opened folders; the file manager windows stay with <see cref="TessoaAdapter"/>.
/// </summary>
public sealed class TessoaDialogAdapter : IFileDialogAdapter
{
    public string Name => "tessoa";

    public bool CanHandle(IntPtr hwnd, string className, string processName) =>
        hwnd != 0 && TessoaWindow.IsPickerClass(className)
        && processName.Equals("tessoa", StringComparison.OrdinalIgnoreCase)
        && TessoaWindow.From(hwnd) is { IsPicker: true };

    public string? GetCurrentPath(IntPtr hwnd) =>
        TessoaWindow.From(hwnd) is { IsPicker: true } window ? TessoaQuery.CurrentFolder(window) : null;

    public bool NavigateTo(IntPtr hwnd, string targetPath) =>
        TessoaWindow.From(hwnd) is { IsPicker: true } window
        && TessoaNavigation.NavigateDialog(window, targetPath, reveal: !Path.EndsInDirectorySeparator(targetPath));

    public bool GetDockBounds(IntPtr hwnd, out AdapterRect rect) => TessoaWindow.TryGetBounds(hwnd, out rect);

    // The dialog draws its own UI and keeps focus in its name box across in-place navigation; there is
    // no child edit control to focus, so bringing the live dialog back to the foreground is all it takes.
    public bool RestoreFocus(IntPtr hwnd) => TessoaWindow.IsLiveAndVisible(hwnd) && TessoaWindow.Activate(hwnd);
}
