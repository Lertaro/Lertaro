using System.IO;
using System.Windows;
using Lertaro.PluginSdk.Services;

using Lertaro.PluginSdk.Abstractions.Plugins.Preview;
using Lertaro.Plugins.CoreExtensions.Preview.Providers;
namespace Lertaro.Plugins.CoreExtensions.Preview.Handlers;

// Previews any file type that has a registered Windows Preview Handler (PDF, Office, RTF, ...), using the
// real system preview instead of the metadata fallback. Auto-discovered by the plugin loader. Handlers are
// pooled (and their prevhost surrogates kept alive) for the preview session, then released together when
// the owning window closes (IPreviewSessionAware).
public class ShellPreviewHandlerProvider : IFilePreviewProvider, IPreviewSessionAware
{
    private readonly PreviewHandlerPool _pool = new();

    public string Name => TranslationService.Get("QuickLook_ShellPreviewProviderName");

    // Prefer the lightweight text provider (5) for its known formats by default. Rich formats still
    // precede its unknown-file heuristic, so a small RTF does not turn into raw source. User order wins.
    public int Priority => 4;
    public int GetPriority(string path, bool isDir) =>
        TextPreviewProvider.IsKnownExtension(Path.GetExtension(path)) ? Priority : 12;

    public bool CanPreview(string path, bool isDir)
    {
        if (isDir || string.IsNullOrEmpty(path)) return false;
        var ext = Path.GetExtension(path);
        if (string.IsNullOrEmpty(ext)) return false;
        return PreviewHandlerRegistry.FindHandlerClsid(ext) != null;
    }

    public UIElement CreatePreview(string path, bool isDir)
    {
        var clsid = PreviewHandlerRegistry.FindHandlerClsid(Path.GetExtension(path));
        return clsid != null
            ? new PreviewHandlerHost(_pool, path, clsid.Value)
            : new DefaultMetadataPreviewProvider().CreatePreview(path, isDir);
    }

    // Session over (owner window closed): release the pooled handlers and their prevhost surrogates. Posted, because
    // the handlers live in the preview apartment and releasing them there queues behind any render still running.
    public void EndPreviewSession() => PreviewStaWorker.Post(_pool.ReleaseAll);
}
