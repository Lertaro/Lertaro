using Lertaro.App.ViewModels.Settings.General;
using Button = System.Windows.Controls.Button;

namespace Lertaro.App.Views.Settings;

public partial class AppearanceSettingsPage : System.Windows.Controls.UserControl
{
    public AppearanceSettingsPage() => InitializeComponent();

    private void ChooseFont_Click(object sender, System.Windows.RoutedEventArgs e)
    {
        if (sender is Button { Tag: UiFontSettingsViewModel fonts, DataContext: UiFontSlot slot } button)
            FamilyPicker.Open(button, slot.Family, family => fonts.ChooseFont(slot.Position, family));
    }

    // See ThemeCardContainerStyle's EventSetter: swallows the auto-scroll WPF triggers whenever a
    // theme card is selected (by click or programmatically), instead of letting it yank the whole
    // settings page to wherever that card happens to sit.
    private void ThemeCard_RequestBringIntoView(object sender, System.Windows.RequestBringIntoViewEventArgs e)
        => e.Handled = true;
}
