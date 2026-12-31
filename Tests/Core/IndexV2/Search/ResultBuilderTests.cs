using Lertaro.Core.IndexV2.Delta;
using Lertaro.Core.IndexV2.Search;
using Lertaro.Core.SearchIndex.Fzf;

namespace Lertaro.Core.Tests.IndexV2.Search;

[TestClass]
public sealed class ResultBuilderTests
{
    [TestMethod]
    public void ToResult_EveryLinkRetainsRawAllocationAcrossRenameWithoutChangingSize()
    {
        using var fixture = LiveIndexFixture.Build("C", [
            LiveIndexFixture.Root(),
            new FileRecord(2, 1, "original", FileRecordFlags.None, 35, allocatedSize: 4096),
            new FileRecord(2, 1, "alias", FileRecordFlags.None, 35, allocatedSize: 4096),
            new FileRecord(3, 1, "folder", FileRecordFlags.Directory),
            new FileRecord(4, 3, "unsupported", FileRecordFlags.None, 300),
        ]);
        fixture.Index.Mutate((snapshot, delta) =>
        {
            SearchResult Result(int row) => ResultBuilder.ToResult(snapshot, delta, new FzfRank(row, 0, 0));
            var first = snapshot.FirstRowForId(2);
            Assert.AreEqual(4096L, Result(first).AllocatedSize);
            Assert.AreEqual(4096L, Result(first + 1).AllocatedSize);
            Assert.IsNull(Result(snapshot.FirstRowForId(3)).AllocatedSize);
            Assert.IsNull(Result(snapshot.FirstRowForId(4)).AllocatedSize);

            DeltaLinkOps.RemoveLinkForRename(delta, 2, 1, "original");
            DeltaLinkOps.AddLink(delta, 2, 3, "renamed", FileRecordFlags.None);
            DeltaLinkOps.UpdateMetadata(delta, 2, 35, 0, 0, 0, 8192);
            var moved = Result(snapshot.Count);
            Assert.AreEqual("renamed", moved.Name);
            Assert.AreEqual(35L, moved.Metadata.Size);
            Assert.AreEqual(8192L, moved.AllocatedSize);
            Assert.AreEqual(8192L, Result(delta.RenamedAway.ContainsKey(first) ? first + 1 : first).AllocatedSize);
        });
    }
}
