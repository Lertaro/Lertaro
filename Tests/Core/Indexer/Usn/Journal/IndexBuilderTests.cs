using Lertaro.Core.Indexer.Usn;
using Lertaro.Core.Indexer.Usn.Journal;

namespace Lertaro.Core.Tests.Indexer.Usn.Journal;

[TestClass]
public sealed class IndexBuilderTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void HandInDrives_FirstWriteFails_StillPublishesLaterDrives(bool journalFirst)
    {
        var drives = new[] { "C", "D", "E" };
        var journals = new (string, UsnDriveIndexResult?)[3];
        var folders = new (string, FileRecordStore?)[3];
        if (journalFirst)
            journals[0] = ("C", JournalResult(7, 100));
        else
            folders[0] = ("C", new FileRecordStore());
        journals[1] = ("D", JournalResult(8, 200));
        folders[2] = ("E", new FileRecordStore());
        var attempted = new List<string>();
        var progress = new List<int>();
        var cancelled = new List<string>();
        void Publish(string drive, int percent)
        {
            attempted.Add(drive);
            if (drive == "C") throw new IOException("Cache write failed.");
            progress.Add(percent);
        }

        var monitors = IndexBuilder.HandInDrives(drives, journals, folders, new bool[3],
            (_, _) => { }, (drive, _, percent, _) => Publish(drive, percent),
            (drive, _, percent, _) => Publish(drive, percent), cancelled.Add);

        CollectionAssert.AreEqual(drives, attempted);
        CollectionAssert.AreEqual(new[] { ("D", 8UL, 200L), ("E", 0UL, 0L) }, monitors);
        CollectionAssert.AreEqual(new[] { 66, 100 }, progress);
        Assert.IsEmpty(cancelled, "A write failure is not a user cancellation.");
    }

    [TestMethod]
    public void HandInDrives_NoResult_ReportsOnlyCancelledScansAsCancelled()
    {
        var cancelled = new List<string>();
        var published = new List<string>();

        var monitors = IndexBuilder.HandInDrives(new[] { "C", "D" },
            new (string, UsnDriveIndexResult?)[2], new (string, FileRecordStore?)[2], new[] { true, false },
            (_, _) => { }, (drive, _, _, _) => published.Add(drive),
            (drive, _, _, _) => published.Add(drive), cancelled.Add);

        CollectionAssert.AreEqual(new[] { "C" }, cancelled);
        Assert.IsEmpty(published);
        Assert.IsEmpty(monitors);
    }

    private static UsnDriveIndexResult JournalResult(ulong journalId, long nextUsn) => new()
    {
        Store = new FileRecordStore(), JournalId = journalId, NextUsn = nextUsn, IsSortedById = true,
    };
}
