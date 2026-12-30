using Lertaro.Core.Services.Search;

namespace Lertaro.Core.Tests.Services.Search;

[TestClass]
public sealed class SearchServiceAdmitsResultTests
{
    [TestMethod]
    [DataRow(FileAttributes.Normal, false)]
    [DataRow(FileAttributes.Hidden, true)]
    [DataRow(FileAttributes.System, true)]
    [DataRow(FileAttributes.Hidden | FileAttributes.System, true)]
    public void AdmitsResult_FiltersHiddenAndSystemUnlessIncludeHidden(FileAttributes attributes, bool hidden)
    {
        var result = new SearchResult { Path = @"C:\dir\file", Attributes = attributes };

        Assert.AreEqual(!hidden, SearchService.AdmitsResult(result, includeHidden: false));
        Assert.IsTrue(SearchService.AdmitsResult(result, includeHidden: true));
    }
}
