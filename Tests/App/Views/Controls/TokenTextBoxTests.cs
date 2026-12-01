using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using Lertaro.App.ViewModels.Settings.General;
using Lertaro.App.Views.Controls;
using Lertaro.Core;

namespace Lertaro.App.Tests.Views.Controls;

[TestClass]
public sealed class TokenTextBoxTests
{
    [StaTestMethod]
    public void ExistingToken_StaysMaskedAndDoesNotOverwriteBinding()
    {
        var settings = new UserSettings { GitHubUpdateToken = "existing-token" };
        var vm = new UpdateMirrorSettingsViewModel(settings);
        var box = new TokenTextBox();
        box.SetBinding(TokenTextBox.TokenProperty, new Binding(nameof(vm.GitHubToken)) { Source = vm, Mode = BindingMode.TwoWay });

        Assert.AreEqual("***", box.Text);
        box.HideToken();
        vm.Save();
        Assert.AreEqual("existing-token", settings.GitHubUpdateToken);
        Assert.IsFalse(box.IsUndoEnabled);
        Assert.IsFalse(box.AllowDrop);
    }

    [StaTestMethod]
    public void Paste_ReplacesMask_RevealsWholeToken_ThenMasksWithoutChangingValue()
    {
        var box = new TokenTextBox { Token = "old-token" };
        Paste(box, "pasted-token");
        Assert.AreEqual("pasted-token", box.Text);
        Assert.AreEqual("pasted-token", box.Token);

        box.HideToken();
        Assert.AreEqual("***", box.Text);
        Assert.AreEqual("pasted-token", box.Token);
    }

    [StaTestMethod]
    public void Paste_ExpiresAfterFiveSeconds()
    {
        var box = new TokenTextBox();
        Paste(box, "pasted-token");
        Assert.AreEqual("pasted-token", box.Text);

        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5.2) };
        timer.Tick += (_, _) => frame.Continue = false;
        try
        {
            timer.Start();
            Dispatcher.PushFrame(frame);
            Assert.AreEqual("***", box.Text);
            Assert.AreEqual("pasted-token", box.Token);
        }
        finally { timer.Stop(); box.HideToken(); }
    }

    [StaTestMethod]
    public void Copy_ReplacesAllClipboardFormatsWithThreeStars_EvenWhileVisible()
    {
        var box = new TokenTextBox();
        Paste(box, "visible-token");
        var data = new DataObject();
        data.SetData(DataFormats.UnicodeText, box.Text);
        data.SetData(DataFormats.Rtf, "visible-token");
        var args = new DataObjectCopyingEventArgs(data, false);
        box.RaiseEvent(args);

        Assert.AreEqual("***", args.DataObject.GetData(DataFormats.UnicodeText));
        Assert.AreEqual("***", args.DataObject.GetData(DataFormats.Rtf));
        box.HideToken();
    }

    [StaTestMethod]
    public void Unload_MasksTokenImmediately()
    {
        var box = new TokenTextBox();
        Paste(box, "test-token");
        box.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
        Assert.AreEqual("***", box.Text);
        Assert.AreEqual("test-token", box.Token);
    }

    [StaTestMethod]
    public void Typing_ReplacesSavedToken_AndFocusLossMasksIt()
    {
        var box = new TokenTextBox { Token = "old-token" };
        var typing = new TextCompositionEventArgs(Keyboard.PrimaryDevice, new TextComposition(InputManager.Current, box, "n"))
        {
            RoutedEvent = TextCompositionManager.PreviewTextInputEvent,
        };
        box.RaiseEvent(typing);
        box.SelectedText = "n";
        Assert.AreEqual("n", box.Text);
        Assert.AreEqual("n", box.Token);

        box.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, box, null)
        {
            RoutedEvent = Keyboard.LostKeyboardFocusEvent,
        });
        Assert.AreEqual("***", box.Text);
        Assert.AreEqual("n", box.Token);
    }

    [StaTestMethod]
    public void EmptyToken_DisplaysEmptyField()
    {
        var box = new TokenTextBox { Token = "token" };
        box.Token = string.Empty;
        Assert.AreEqual(string.Empty, box.Text);
    }

    private static void Paste(TokenTextBox box, string text)
    {
        var args = new DataObjectPastingEventArgs(new DataObject(DataFormats.UnicodeText, text), false, DataFormats.UnicodeText);
        box.RaiseEvent(args);
        Assert.IsFalse(args.CommandCancelled);
        box.SelectedText = text;
    }
}
