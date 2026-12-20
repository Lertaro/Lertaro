using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Lertaro.App.Views.Settings;
using Lertaro.Core.SearchIndex;

namespace Lertaro.App.Tests.Views.Settings;

[TestClass]
public sealed class FontPickerTests
{
    [StaTestMethod]
    public void LocalizedNamesAndSourceAreSearchableWithoutChangingTheSavedName()
    {
        var language = XmlLanguage.GetLanguage("zh-CN");
        var family = Fonts.SystemFontFamilies.FirstOrDefault(f => f.FamilyNames.ContainsKey(language))
            ?? new FontFamily("Segoe UI");
        var entry = new FontPicker.FontEntry(family, language);
        Assert.AreEqual(family.FamilyNames.TryGetValue(language, out var local) ? local : family.Source, entry.DisplayName);
        Assert.IsTrue(entry.Matches(FuzzyQuery.Parse(family.Source.ToUpperInvariant())));
        foreach (var name in family.FamilyNames.Values)
        {
            Assert.IsTrue(entry.HasName(name));
            Assert.IsTrue(entry.Matches(FuzzyQuery.Parse(name[..Math.Min(2, name.Length)])));
        }
        Assert.IsFalse(entry.Matches(FuzzyQuery.Parse("no-such-family-00000000")));
    }

    [StaTestMethod]
    public void SearchPreviewsOnlyAndOnlyConfirmationReturnsTheSelectedFamily()
    {
        var page = new AppearanceSettingsPage();
        var picker = page.FamilyPicker;
        var anchor = new Button();
        var host = new Window
        {
            Content = new StackPanel { Children = { anchor, page } },
            Left = -10000, Top = -10000, Width = 800, Height = 600,
            ShowActivated = false, ShowInTaskbar = false, WindowStyle = WindowStyle.None
        };
        var applied = new List<string>();
        try
        {
            host.Show();
            host.UpdateLayout();
            picker.Open(anchor, "Segoe UI", applied.Add);
            host.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            Assert.IsTrue(picker.Flyout.IsOpen);
            Assert.IsNotNull(picker.Families.ItemContainerStyle);
            Assert.IsNotNull(picker.Confirm.Style);
            Assert.AreEqual("Segoe UI", TextElement.GetFontFamily(picker.Sample).Source);
            picker.Search.Text = "  aRiAL  ";
            Assert.IsTrue(picker.Families.HasItems);
            Assert.IsTrue(picker.Confirm.IsEnabled);
            Assert.AreEqual("Arial", TextElement.GetFontFamily(picker.Sample).Source);
            Assert.IsEmpty(applied);

            picker.Search.Text = "no-such-family-00000000";
            Assert.IsFalse(picker.Families.HasItems);
            Assert.IsFalse(picker.Confirm.IsEnabled);
            Assert.AreEqual(Visibility.Collapsed, picker.Preview.Visibility);
            Press(Key.Enter);
            Assert.IsTrue(picker.Flyout.IsOpen);
            picker.Search.Clear();
            Assert.AreEqual(Visibility.Visible, picker.Preview.Visibility);
            Assert.IsTrue(picker.Confirm.IsEnabled);
            Press(Key.Escape);
            Assert.IsFalse(picker.Flyout.IsOpen);
            Assert.IsEmpty(applied);

            picker.Open(anchor, null, applied.Add);
            Assert.AreEqual("", picker.Search.Text);
            picker.Cancel.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Assert.IsFalse(picker.Flyout.IsOpen);
            Assert.IsEmpty(applied);

            picker.Open(anchor, null, applied.Add);
            picker.Search.Text = "segoe";
            Press(Key.Down);
            Assert.AreEqual(1, picker.Families.SelectedIndex);
            Press(Key.Up);
            Assert.AreEqual(0, picker.Families.SelectedIndex);
            var expected = TextElement.GetFontFamily(picker.Sample).Source;
            Press(Key.Enter);
            Assert.IsFalse(picker.Flyout.IsOpen);
            CollectionAssert.AreEqual(new[] { expected }, applied);
        }
        finally
        {
            picker.Flyout.IsOpen = false;
            host.Close();
        }

        void Press(Key key) => picker.Search.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,
            PresentationSource.FromVisual(picker.Search), 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
    }
}
