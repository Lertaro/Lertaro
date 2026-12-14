using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;

namespace Lertaro.App.Helpers.Visuals;

public sealed class MenuPopup : Popup
{
    protected override void OnOpened(EventArgs e)
    {
        // WPF can create a new HWND on every open. Keep the opaque child rectangular so it fills
        // the entire client area even when the compositor leaves the corners square.
        if (Child is Border border && PresentationSource.FromVisual(border) is HwndSource source)
            DwmWindowCorners.ApplyMenuCorners(source.Handle, border.BorderBrush);

        base.OnOpened(e);
    }
}
