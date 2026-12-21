using System.Windows.Input;
using System.Windows.Threading;
using TextBox = System.Windows.Controls.TextBox;

namespace Lertaro.App.Views.Controls;

// WPF normally defers the Text binding until the IME commits. Publish the complete
// visible text without editing the composition, its selection or its caret (#625).
internal sealed class SearchBoxComposition
{
    private readonly SearchBoxControl _owner;
    private readonly DispatcherTimer _preview = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private bool _edited;
    private bool _ending;

    internal bool IsActive { get; private set; }
    internal event Action<bool>? Completed;

    // Candidate navigation must reach the IME before any result or plugin shortcut.
    // An enabled but idle IME can also report ImeProcessed. Keep ordinary shortcuts then.
    internal bool OwnsKey(Key key, ModifierKeys modifiers) =>
        IsActive && (key == Key.ImeProcessed || (modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) == 0);

    internal SearchBoxComposition(SearchBoxControl owner)
    {
        _owner = owner;
        var box = owner.SearchTextBox;
        TextCompositionManager.AddPreviewTextInputStartHandler(box, (_, _) => Begin());
        TextCompositionManager.AddPreviewTextInputUpdateHandler(box, (_, _) => Begin());
        TextCompositionManager.AddPreviewTextInputHandler(box, (_, _) => End());
        box.LostKeyboardFocus += (_, _) => End();
        box.TextChanged += (_, _) =>
        {
            if (!IsActive)
            {
                Publish();
                return;
            }

            _edited = true;
            _preview.Stop();
            if (!_ending && !owner.IsInActionsMode)
                _preview.Start();
        };
        _preview.Tick += (_, _) =>
        {
            _preview.Stop();
            if (IsActive && !owner.IsInActionsMode)
                Publish();
        };
    }

    private void Publish()
    {
        var box = _owner.SearchTextBox;
        if (box.Text != _owner.SearchText)
            box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
    }

    private void Begin()
    {
        IsActive = true;
        _ending = false;
    }

    private void End()
    {
        if (!IsActive || _ending) return;
        _preview.Stop();
        // Plain text starts and ends before the edit. Keep that path synchronous.
        if (!_edited)
        {
            IsActive = false;
            return;
        }

        // Korean can commit a syllable and start the next one in a single keystroke.
        // Wait for the final TextChanged and skip the intermediate committed prefix.
        _ending = true;
        _owner.Dispatcher.InvokeAsync(() =>
        {
            if (!_ending) return;
            _ending = false;
            _edited = false;
            var alreadyPublished = _owner.SearchTextBox.Text == _owner.SearchText;
            Completed?.Invoke(alreadyPublished);
            IsActive = false;
            Publish();
        }, DispatcherPriority.DataBind);
    }
}
