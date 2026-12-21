using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using Lertaro.App.ViewModels.Search.Dispatch;

namespace Lertaro.App.Tests.Views.Controls;

[TestClass]
public sealed class SearchBoxCompositionTests
{
    private static void Raise(TextBox box, RoutedEvent stage) =>
        box.RaiseEvent(new TextCompositionEventArgs(Keyboard.PrimaryDevice,
            new TextComposition(InputManager.Current, box, string.Empty)) { RoutedEvent = stage });

    private static void Pump() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    private static void Preview()
    {
        // Let the actual dispatcher timer expire before processing its tick.
        Thread.Sleep(160);
        Pump();
    }

    [StaTestMethod]
    public void KoreanPreview_KeepsSelectionAndDoesNotRepeatOnCommit()
    {
        var search = new SearchBoxControl { SearchText = "러" };
        var box = search.SearchTextBox;
        Pump();
        box.CaretIndex = 1;
        bool? reused = null;
        search.Composition.Completed += same => reused = same;
        Raise(box, TextCompositionManager.PreviewTextInputStartEvent);
        box.SelectedText = "타";
        box.Select(1, 1);
        Assert.AreEqual("러", search.SearchText);
        Preview();
        Assert.AreEqual("러타", search.SearchText);
        Assert.AreEqual("타", box.SelectedText);
        Assert.IsNull(reused);
        Raise(box, TextCompositionManager.PreviewTextInputEvent);
        Pump();
        Assert.AreEqual(true, reused);
        Assert.IsFalse(search.Composition.IsActive);
        Assert.IsTrue(BindingOperations.IsDataBound(box, TextBox.TextProperty));
    }

    [StaTestMethod]
    public void CandidateKeysStayWithIme_OrdinaryShortcutsRemainAvailable()
    {
        var search = new SearchBoxControl();
        var composition = search.Composition;
        var box = search.SearchTextBox;
        Assert.IsFalse(composition.OwnsKey(Key.ImeProcessed, ModifierKeys.None));
        Raise(box, TextCompositionManager.PreviewTextInputStartEvent);
        foreach (var key in new[] { Key.Down, Key.Up, Key.Enter, Key.Tab, Key.Space, Key.Escape, Key.Back, Key.Right })
            Assert.IsTrue(composition.OwnsKey(key, ModifierKeys.None), key.ToString());
        Assert.IsTrue(composition.OwnsKey(Key.ImeProcessed, ModifierKeys.Control));
        Assert.IsFalse(composition.OwnsKey(Key.D1, ModifierKeys.Control));
        Assert.IsFalse(composition.OwnsKey(Key.System, ModifierKeys.Alt));
        Raise(box, TextCompositionManager.PreviewTextInputEvent);
        Assert.IsFalse(composition.OwnsKey(Key.Enter, ModifierKeys.None));
    }

    private sealed class QueryTarget
    {
        public List<string> Terms { get; } = [];
        public string Query
        {
            get;
            set
            {
                field = value;
                if (PluginTriggerQuery.Match(value, ["ni", "set"], out var term))
                    Terms.Add(term);
            }
        } = "";
    }

    [StaTestMethod]
    public void QuickCommit_SkipsIntermediatePluginTrigger_AndNormalTypingStillPublishes()
    {
        var search = new SearchBoxControl();
        var target = new QueryTarget();
        search.SetBinding(SearchBoxControl.SearchTextProperty, new Binding(nameof(QueryTarget.Query)) { Source = target, Mode = BindingMode.TwoWay });
        var box = search.SearchTextBox;
        Pump();
        Raise(box, TextCompositionManager.PreviewTextInputStartEvent);
        box.SelectedText = "ni hao";
        Raise(box, TextCompositionManager.PreviewTextInputEvent);
        box.SelectAll();
        box.SelectedText = "你好";
        Pump();
        Assert.AreEqual("你好", search.SearchText);
        Preview();
        Assert.AreEqual("你好", search.SearchText);
        Assert.IsEmpty(target.Terms);
        box.SelectAll();
        box.SelectedText = "set 你好";
        CollectionAssert.AreEqual(new[] { "你好" }, target.Terms);
        Raise(box, TextCompositionManager.PreviewTextInputStartEvent);
        box.SelectAll();
        box.SelectedText = "set 러타";
        Preview();
        CollectionAssert.AreEqual(new[] { "你好", "러타" }, target.Terms);
        Raise(box, TextCompositionManager.PreviewTextInputEvent);
        Pump();
        Assert.HasCount(2, target.Terms);
        box.Clear();
        Assert.AreEqual("", search.SearchText);
    }

    [StaTestMethod]
    public void ConsecutiveCompositions_SettleOnce_AndCancellationRestoresOriginalQuery()
    {
        var search = new SearchBoxControl();
        var box = search.SearchTextBox;
        Pump();
        var commits = 0;
        search.Composition.Completed += _ => commits++;
        Raise(box, TextCompositionManager.PreviewTextInputStartEvent);
        box.SelectedText = "にほん";
        Raise(box, TextCompositionManager.PreviewTextInputEvent);
        Raise(box, TextCompositionManager.PreviewTextInputStartEvent);
        box.SelectAll();
        box.SelectedText = "二本";
        Preview();
        Assert.AreEqual(0, commits);
        Assert.AreEqual("二本", search.SearchText);
        Raise(box, TextCompositionManager.PreviewTextInputUpdateEvent);
        box.SelectAll();
        box.SelectedText = "日本";
        Preview();
        Assert.AreEqual("日本", search.SearchText);
        box.Clear();
        Raise(box, TextCompositionManager.PreviewTextInputEvent);
        Pump();
        Assert.AreEqual("", search.SearchText);
        Assert.AreEqual(1, commits);
    }

    [StaTestMethod]
    public void ActionsMode_SuppressesPreview_AndFocusLossEndsComposition()
    {
        var search = new SearchBoxControl { IsInActionsMode = true };
        var box = search.SearchTextBox;
        Pump();
        Raise(box, TextCompositionManager.PreviewTextInputStartEvent);
        box.SelectedText = "set test";
        Preview();
        Assert.AreEqual("", search.SearchText);
        box.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, box, null)
        {
            RoutedEvent = Keyboard.LostKeyboardFocusEvent
        });
        Pump();
        Assert.IsFalse(search.Composition.IsActive);
        Assert.AreEqual("set test", search.SearchText);
    }
}
