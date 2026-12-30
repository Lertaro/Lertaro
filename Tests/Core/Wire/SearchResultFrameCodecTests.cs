using Lertaro.Core.Wire;

namespace Lertaro.Core.Tests.Wire;

[TestClass]
public sealed class SearchResultFrameCodecTests
{
    [TestMethod]
    public void ReadPayload_PreservesLegacyUnknownAndRejectsBrokenAllocationTails()
    {
        var result = new SearchResult { Name = "payload.bin", Path = @"C:\payload.bin", Drive = "C" };
        var buffer = new byte[SearchResultFrameCodec.MaxPayloadSize(result)];
        var length = SearchResultFrameCodec.WritePayload(buffer, result);
        Assert.IsNull(SearchResultFrameCodec.ReadPayload(buffer[..length]).AllocatedSize);
        Assert.ThrowsExactly<InvalidDataException>(() => SearchResultFrameCodec.ReadPayload(buffer[..(length + 1)]));
        BitConverter.GetBytes(-1L).CopyTo(buffer, length);
        Assert.ThrowsExactly<InvalidDataException>(() => SearchResultFrameCodec.ReadPayload(buffer[..(length + 8)]));
    }
}
