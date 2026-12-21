using Lertaro.App.ViewModels.Search;

namespace Lertaro.App.Tests.ViewModels.Search;

[TestClass]
[DoNotParallelize]
public sealed class SearchExecutionViewModelTests
{
    [StaTestMethod]
    public void IdenticalPromptRowsStillBelongToTheLatestQuery()
    {
        using var vm = new QuickSearchViewModel { IsInlineSearchContext = true };
        // Both bare exclusion bypasses resolve to the same keep-typing prompt without IPC.
        vm.SearchQuery = "*";
        Assert.AreEqual("*", vm.Search.ResultsQuery);
        Assert.HasCount(1, vm.Results);
        var prompt = vm.Results[0];
        vm.SearchQuery = "* ";
        Assert.AreEqual("* ", vm.Search.ResultsQuery);
        Assert.AreSame(prompt, vm.Results[0]);
    }
}
