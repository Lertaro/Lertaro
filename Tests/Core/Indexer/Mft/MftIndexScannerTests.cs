using Lertaro.Core.Indexer.Mft;

namespace Lertaro.Core.Tests.Indexer.Mft;

[TestClass]
public sealed class MftIndexScannerTests
{
    [TestMethod]
    public void ApplyStreamAllocation_NameOnlyRowsReceiveAllocationFromSeparateExtent()
    {
        List<FileRecord> links = [
            new FileRecord(12, 1, "original", FileRecordFlags.None, 4000),
            new FileRecord(12, 4, "peer", FileRecordFlags.None, 4000),
            new FileRecord(15, 4, "unrelated", FileRecordFlags.None, 100),
        ];

        MftIndexScanner.ApplyStreamAllocation(links, [0, 1], 4096);

        Assert.AreEqual(4096L, links[0].AllocatedSize);
        Assert.AreEqual(4096L, links[1].AllocatedSize);
        Assert.AreEqual(-1L, links[2].AllocatedSize);
    }

    [TestMethod]
    public void ResolveRecordOwner_BaseRecord_UsesSequenceAndRecordIndex()
    {
        var owner = MftIndexScanner.ResolveRecordOwner(0, 7, 123);

        Assert.AreEqual((UInt128)0x0007_0000_0000_007B, owner);
    }

    [TestMethod]
    public void ResolveRecordOwner_ExtensionRecord_UsesBaseReference()
    {
        const ulong baseReference = 0x0003_0000_0000_002A;

        var owner = MftIndexScanner.ResolveRecordOwner(baseReference, 9, 88);

        Assert.AreEqual((UInt128)baseReference, owner);
    }

    [TestMethod]
    public void LimitExtentBytes_ValidLengthStopsAtMftEnd() => Assert.AreEqual(4096L, MftIndexScanner.LimitExtentBytes(8192, 4096));

    [TestMethod]
    public void LimitExtentBytes_LargerValidLengthKeepsEntireExtent() => Assert.AreEqual(8192L, MftIndexScanner.LimitExtentBytes(8192, 16384));
}
