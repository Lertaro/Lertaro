using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using Lertaro.App.Services;
using Lertaro.Core.SearchIndex;
using Button = System.Windows.Controls.Button;
using FontFamily = System.Windows.Media.FontFamily;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace Lertaro.App.Views.Settings;

public partial class FontPicker : System.Windows.Controls.UserControl
{
    private FontEntry[] _fonts = [];
    private Action<string>? _apply;

    public FontPicker() => InitializeComponent();

    internal void Open(Button anchor, string? current, Action<string> apply)
    {
        var language = AppTypography.ResolveLanguage(TranslationManager.Instance.CurrentCulture);
        // A comma separates families in the saved WPF fallback chain.
        _fonts = System.Windows.Media.Fonts.SystemFontFamilies
            .Where(f => !f.Source.Contains(','))
            .Select(f => new FontEntry(f, language))
            .OrderBy(f => f.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();

        Search.Clear();
        _apply = apply;
        Families.ItemsSource = _fonts;
        Families.SelectedItem = _fonts.FirstOrDefault(f => f.HasName(current)) ?? _fonts.FirstOrDefault();
        Flyout.PlacementTarget = anchor;
        Flyout.HorizontalOffset = anchor.ActualWidth - Panel.Width;
        Flyout.IsOpen = true;
    }

    private void Flyout_Opened(object sender, EventArgs e)
    {
        Search.Focus();
        if (Families.SelectedItem != null) Families.ScrollIntoView(Families.SelectedItem);
    }

    private void Flyout_Closed(object sender, EventArgs e)
    {
        _apply = null;
        Flyout.PlacementTarget = null;
        Families.ItemsSource = null;
        _fonts = [];
    }

    private void Search_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!Flyout.IsOpen) return;
        var query = FuzzyQuery.Parse(Search.Text.Trim());
        var matches = query.IsEmpty ? _fonts : _fonts.Where(f => f.Matches(query)).ToArray();
        Families.ItemsSource = matches;
        Families.SelectedItem = matches.FirstOrDefault(f => f.HasName(query.Text)) ?? matches.FirstOrDefault();
        if (Families.SelectedItem != null) Families.ScrollIntoView(Families.SelectedItem);
    }

    private void Families_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var selected = Families.SelectedItem as FontEntry;
        Confirm.IsEnabled = selected != null;
        Preview.Visibility = selected == null ? Visibility.Collapsed : Visibility.Visible;
        TextElement.SetFontFamily(Sample, selected?.Family ?? AppTypography.UiFont);
    }

    private void Panel_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.None) return;
        if (e.Key == Key.Escape) Close(false);
        else if (e.Key == Key.Enter) Close(!Cancel.IsKeyboardFocused);
        else if (e.OriginalSource == Search && e.Key is Key.Up or Key.Down && Families.HasItems)
        {
            Families.SelectedIndex = Math.Clamp(Families.SelectedIndex + (e.Key == Key.Down ? 1 : -1), 0, Families.Items.Count - 1);
            Families.ScrollIntoView(Families.SelectedItem);
        }
        else return;
        e.Handled = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => Close(false);
    private void Confirm_Click(object sender, RoutedEventArgs e) => Close(true);

    private void Close(bool confirm)
    {
        var family = confirm ? (Families.SelectedItem as FontEntry)?.Family.Source : null;
        if (confirm && family == null) return;
        var apply = _apply;
        var anchor = Flyout.PlacementTarget;
        Flyout.IsOpen = false;
        anchor?.Focus();
        if (family != null) apply?.Invoke(family);
    }

    internal sealed class FontEntry(FontFamily family, XmlLanguage language)
    {
        public FontFamily Family { get; } = family;
        public string DisplayName { get; } = family.FamilyNames.TryGetValue(language, out var local) ? local : family.Source;
        public bool ShowSource => !DisplayName.Equals(Family.Source, StringComparison.OrdinalIgnoreCase);
        private readonly string[] _names = family.FamilyNames.Values.Append(family.Source).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

        public bool HasName(string? name) => _names.Contains(name, StringComparer.OrdinalIgnoreCase);
        public bool Matches(FuzzyQuery query) => _names.Any(name =>
            name.Contains(query.Text, StringComparison.OrdinalIgnoreCase) || query.IsMatch(name));
        public override string ToString() => DisplayName;
    }
}
