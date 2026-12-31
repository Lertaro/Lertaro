using System.Windows.Input;
using Lertaro.App.Helpers;
using Lertaro.App.Services;
using Lertaro.Core;

namespace Lertaro.App.ViewModels.Settings.General;

/// <summary>
/// The Appearance page's UI typography: up to <see cref="UiFontSettings.MaxFamilies"/> custom families
/// tried in order ahead of the app's built-in default, plus the Normal/Large text-size tier. Changes apply
/// live, like theme picks.
/// </summary>
public sealed class UiFontSettingsViewModel : ViewModelBase
{
    private readonly UserSettings _userSettings;
    private IReadOnlyList<UiFontSlot> _slots;
    private IReadOnlyList<FontSizeOption>? _fontSizeOptions;

    public UiFontSettingsViewModel(UserSettings userSettings)
    {
        _userSettings = userSettings;
        _slots = BuildSlots();
        ClearFontCommand = new RelayCommand<int>(position => ClearFont(position));
    }

    public IReadOnlyList<UiFontSlot> Slots => _slots;
    public ICommand ClearFontCommand { get; }

    public IReadOnlyList<FontSizeOption> FontSizeOptions => _fontSizeOptions ??=
    [
        new(UiFontSizeModes.Normal, TranslationManager.Instance["Appearance_FontSizeNormal"]),
        new(UiFontSizeModes.Large, TranslationManager.Instance["Appearance_FontSizeLarge"])
    ];

    // Live-applied and saved immediately, matching the theme and font-family choices on this page.
    public string UiFontSize
    {
        get => UiFontSizeModes.Normalize(_userSettings.UiFontSize);
        set
        {
            var normalized = UiFontSizeModes.Normalize(value);
            if (UiFontSize == normalized) return;
            _userSettings.UiFontSize = normalized;
            _userSettings.Save();
            if (System.Windows.Application.Current is { } app)
                AppTypography.ApplyFontSize(app.Resources, normalized);
            OnPropertyChanged();
        }
    }

    // The option labels are captured translations, so the Appearance view model's language handler
    // rebuilds the list and re-selects the current value once WPF has rebound ItemsSource.
    internal void NotifyLanguageChanged()
    {
        _fontSizeOptions = null;
        OnPropertyChanged(nameof(FontSizeOptions));
        System.Windows.Application.Current?.Dispatcher.BeginInvoke(
            new Action(() => OnPropertyChanged(nameof(UiFontSize))),
            System.Windows.Threading.DispatcherPriority.Loaded);
    }

    internal void ChooseFont(int position, string family)
    {
        var index = position - 1;
        // Rows only accept a font for their own position, or the next empty one: holes in a fallback
        // chain would leave later rows without a preceding family to fall back from.
        if (index < 0 || index >= UiFontSettings.MaxFamilies || index > _userSettings.UiFontFamilies.Count
            || string.IsNullOrWhiteSpace(family)) return;
        if (index < _userSettings.UiFontFamilies.Count)
            _userSettings.UiFontFamilies[index] = family;
        else
            _userSettings.UiFontFamilies.Add(family);
        Commit();
    }

    private void ClearFont(int position)
    {
        var index = position - 1;
        if (index < 0 || index >= _userSettings.UiFontFamilies.Count) return;
        // RemoveAt rather than leaving a hole, so the remaining families keep their fallback order.
        _userSettings.UiFontFamilies.RemoveAt(index);
        Commit();
    }

    private void Commit()
    {
        _userSettings.UiFontFamilies = UiFontSettings.Normalize(_userSettings.UiFontFamilies);
        _userSettings.Save();
        if (System.Windows.Application.Current is { } app)
            AppTypography.ApplyUiFont(app.Resources, _userSettings.UiFontFamilies);
        _slots = BuildSlots();
        OnPropertyChanged(nameof(Slots));
    }

    private IReadOnlyList<UiFontSlot> BuildSlots()
    {
        var families = _userSettings.UiFontFamilies;
        return Enumerable.Range(0, UiFontSettings.MaxFamilies)
            .Select(i => new UiFontSlot(i + 1, i < families.Count ? families[i] : null, i <= families.Count))
            .ToArray();
    }
}

public sealed record UiFontSlot(int Position, string? Family, bool CanChoose)
{
    public bool HasFamily => !string.IsNullOrWhiteSpace(Family);
}

public sealed record FontSizeOption(string Value, string Label);
