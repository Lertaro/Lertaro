using Lertaro.Core.IndexV2.Space;
using Lertaro.Core.Services.Search;
using Lertaro.Core.Wire;

namespace Lertaro.Core.Tests.Services.Search;

[TestClass]
public sealed class SearchServiceSpaceExtensionsTests
{
    [TestMethod]
    public void MergeSpaceEntries_LogicalOnlyServiceCannotSupplyDiskUsage()
    {
        var local = new SpaceIndexEntry(@"C:\", "C", 5000, true, false);
        var response = new PipeResponse { Kind = PipeResponseKind.SpaceEntries, SpaceEntries = [local] };

        Assert.ThrowsExactly<InvalidDataException>(() =>
            SearchServiceSpaceExtensions.MergeSpaceEntries(response, [], SpaceEntryFilters.SizeOnDisk));
        Assert.AreEqual(local, SearchServiceSpaceExtensions.MergeSpaceEntries(response, [], SpaceEntryFilters.None).Single());
    }

    [TestMethod]
    public void MergeSpaceEntries_ServiceFailureAllowsNetworkFallbackOnlyForLogicalSize()
    {
        var network = new SpaceIndexEntry(@"\\server\share", "share", 123, true, false);
        var response = new PipeResponse { Kind = PipeResponseKind.Error, Message = "Service unavailable" };

        Assert.ThrowsExactly<IOException>(() =>
            SearchServiceSpaceExtensions.MergeSpaceEntries(response, [network], SpaceEntryFilters.SizeOnDisk));
        Assert.AreEqual(network, SearchServiceSpaceExtensions.MergeSpaceEntries(response, [network], SpaceEntryFilters.None).Single());
    }

    [TestMethod]
    public void MergeSpaceEntries_PreservesPartialAllocationFromCompatibleService()
    {
        var root = new SpaceIndexEntry(@"C:\", "C", 4096, true, false) { IsSizeOnDisk = true, IsPartial = true };
        var response = new PipeResponse { Kind = PipeResponseKind.SpaceEntries, SpaceEntries = [root] };

        var entries = SearchServiceSpaceExtensions.MergeSpaceEntries(response, [], SpaceEntryFilters.SizeOnDisk);
        Assert.AreEqual(root, entries.Single());
    }
}
