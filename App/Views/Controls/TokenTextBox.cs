using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using DataFormats = System.Windows.DataFormats;
using DataObject = System.Windows.DataObject;
using TextBox = System.Windows.Controls.TextBox;

namespace Lertaro.App.Views.Controls;

// Keeps the bound token separate from display text so masking never writes "***" into settings.
public sealed class TokenTextBox : TextBox
{
    private const string Mask = "***";
    private readonly DispatcherTimer _hideTimer;
    private bool _updating;
    private bool _editing;

    public static readonly DependencyProperty TokenProperty = DependencyProperty.Register(
        nameof(Token), typeof(string), typeof(TokenTextBox),
        new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            (sender, _) => ((TokenTextBox)sender).OnTokenChanged()));

    public string Token
    {
        get => (string)GetValue(TokenProperty);
        set => SetValue(TokenProperty, value);
    }

    public TokenTextBox()
    {
        IsUndoEnabled = false;
        AllowDrop = false;
        _hideTimer = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher) { Interval = TimeSpan.FromSeconds(5) };
        _hideTimer.Tick += (_, _) => HideToken();
        Unloaded += (_, _) => HideToken();
        DataObject.AddPastingHandler(this, OnPasting);
        DataObject.AddCopyingHandler(this, OnCopying);
    }

    protected override void OnPreviewTextInput(TextCompositionEventArgs e)
    {
        BeginEditing();
        base.OnPreviewTextInput(e);
    }

    protected override void OnPreviewKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        if (!_editing && e.Key is Key.Back or Key.Delete)
        {
            SetCurrentValue(TokenProperty, string.Empty);
            HideToken();
            e.Handled = true;
        }
        else if (e.Key == Key.Space) BeginEditing();
        base.OnPreviewKeyDown(e);
    }

    protected override void OnTextChanged(TextChangedEventArgs e)
    {
        base.OnTextChanged(e);
        if (_updating) return;
        _editing = true;
        _updating = true;
        try { SetCurrentValue(TokenProperty, Text); }
        finally { _updating = false; }
        _hideTimer.Stop();
        _hideTimer.Start();
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        HideToken();
        base.OnLostKeyboardFocus(e);
    }

    private void OnTokenChanged()
    {
        if (!_updating) HideToken();
    }

    private void BeginEditing()
    {
        if (_editing) return;
        // Typing over a masked value replaces it; focusing alone must never reveal a saved token.
        _editing = true;
        SetDisplayText(string.Empty);
    }

    private void OnPasting(object sender, DataObjectPastingEventArgs e)
    {
        if (!e.DataObject.GetDataPresent(DataFormats.UnicodeText))
        {
            e.CancelCommand();
            return;
        }
        BeginEditing();
    }

    private static void OnCopying(object sender, DataObjectCopyingEventArgs e)
    {
        if (e.IsDragDrop)
        {
            e.CancelCommand();
            return;
        }
        // Replace every clipboard representation, including rich text containing the visible token.
        foreach (var format in e.DataObject.GetFormats()) e.DataObject.SetData(format, Mask);
        e.DataObject.SetData(DataFormats.UnicodeText, Mask);
    }

    internal void HideToken()
    {
        _hideTimer.Stop();
        _editing = false;
        SetDisplayText(string.IsNullOrEmpty(Token) ? string.Empty : Mask);
    }

    private void SetDisplayText(string text)
    {
        _updating = true;
        try { Text = text; }
        finally { _updating = false; }
    }
}
