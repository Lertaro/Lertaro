using System.IO;
using System.Text.Json;
using Lertaro.App.Services.InlineSearch;
using Lertaro.Core;

namespace Lertaro.App.Tests.Services.InlineSearch;

[TestClass]
public sealed class DialogFolderHistoryTests
{
    private const string Editor = @"C:\Apps\editor.exe";
    private const string Portable = @"D:\Apps\editor.exe";
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json");
    private readonly UserSettings _settings = new();

    [TestCleanup]
    public void Cleanup() => File.Delete(_file);

    [TestMethod]
    public async Task Visits_ShareOpenAndSaveHistoryButKeepDistinctProgramPathsSeparate()
    {
        var store = new DialogFolderHistory(_file);
        var intermediate = store.ObserveAsync(Editor, @"C:\intermediate", _settings);
        await Task.WhenAll(intermediate, store.ObserveAsync(Editor, @"C:\Projects\", _settings),
            store.ObserveAsync(Portable, @"\\server\share\project", _settings));
        await store.ObserveAsync(Editor, @"D:\Other", _settings);
        await store.ObserveAsync(Editor.ToUpperInvariant(), @"c:\projects", _settings);

        var reopened = new DialogFolderHistory(_file);
        CollectionAssert.AreEqual(new[] { @"c:\projects", @"D:\Other" }, reopened.Folders(Editor, _settings).ToArray());
        CollectionAssert.AreEqual(new[] { @"\\server\share\project" }, reopened.Folders(Portable, _settings).ToArray());
        Assert.IsEmpty(reopened.Folders(null, _settings));
    }

    [TestMethod]
    public async Task Apply_LimitsEachProgramAndDoesNotResurrectTrimmedRows()
    {
        Assert.IsTrue(_settings.EnableDialogFolderHistory);
        Assert.AreEqual(5, _settings.DialogFolderHistoryLimit);
        File.WriteAllText(_file, JsonSerializer.Serialize(Enumerable.Range(0, 6)
            .SelectMany(i => new[] { new DialogFolderVisit(Editor, $@"D:\{i}"), new DialogFolderVisit(Portable, $@"E:\{i}") })));
        var store = new DialogFolderHistory(_file);
        await store.ObserveAsync(Editor, @"C:\Newest", _settings);
        Assert.HasCount(10, store.Snapshot());
        store.Apply(_settings, true, 2, new HashSet<DialogFolderVisit>(), false);
        var reopened = new DialogFolderHistory(_file);
        Assert.HasCount(4, reopened.Snapshot());
        CollectionAssert.AreEqual(new[] { @"C:\Newest", @"D:\0" }, reopened.Folders(Editor, _settings).ToArray());
        CollectionAssert.AreEqual(new[] { @"E:\0", @"E:\1" }, reopened.Folders(Portable, _settings).ToArray());
    }

    [TestMethod]
    public async Task Disable_StopsSuggestionsAndPendingWritesButPreservesExistingHistory()
    {
        var store = new DialogFolderHistory(_file);
        await store.ObserveAsync(Editor, @"C:\Saved", _settings);
        var pending = store.ObserveAsync(Editor, @"C:\Pending", _settings);
        store.Apply(_settings, false, 5, new HashSet<DialogFolderVisit>(), false);
        await store.ObserveAsync(Editor, @"C:\Off", _settings);
        Assert.IsEmpty(store.Folders(Editor, _settings));
        store.Apply(_settings, true, 5, new HashSet<DialogFolderVisit>(), false);
        await pending;
        Assert.AreEqual(@"C:\Saved", store.Folders(Editor, _settings).Single());
    }

    [TestMethod]
    public async Task Remove_PreservesLaterVisitsAndClearCancelsPendingWrite()
    {
        var store = new DialogFolderHistory(_file);
        await store.ObserveAsync(Editor, @"C:\One", _settings);
        var removed = store.Snapshot().ToHashSet();
        await store.ObserveAsync(Portable, @"C:\One", _settings);
        var other = store.ObserveAsync(Editor, @"C:\Other", _settings);
        store.Apply(_settings, true, 5, removed, false);
        Assert.AreEqual(Portable, store.Snapshot().Single().Program);
        await other;
        Assert.AreEqual(@"C:\Other", store.Folders(Editor, _settings).Single());

        var pending = store.ObserveAsync(Editor, @"C:\Pending", _settings);
        store.Apply(_settings, true, 5, removed, true);
        await pending;
        Assert.IsEmpty(new DialogFolderHistory(_file).Snapshot());
    }

    [TestMethod]
    public async Task InvalidPathsAreIgnoredAndCorruptFilesAreNotOverwritten()
    {
        var store = new DialogFolderHistory(_file);
        await store.ObserveAsync(Editor, "shell:AppsFolder", _settings);
        await store.ObserveAsync("", @"C:\Projects", _settings);
        Assert.IsFalse(File.Exists(_file));
        File.WriteAllText(_file, "{");
        Assert.IsEmpty(store.Snapshot());
        await store.ObserveAsync(Editor, @"C:\New", _settings);
        Assert.AreEqual("{", File.ReadAllText(_file));
    }
}
