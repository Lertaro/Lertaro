using Lertaro.App.Services.Update;
using Lertaro.Core;

namespace Lertaro.App.Tests.Services.Update;

[TestClass]
public sealed class UpdateInstallerTests
{
    [TestMethod]
    [DataRow("https://github.com/org/repo/releases/download/v1/app.zip")]
    [DataRow("https://github.com/org/repo/releases/download/v1/app.zip.sig")]
    [DataRow("https://api.github.com/repos/org/repo/releases/latest")]
    [DataRow("https://GITHUB.COM/org/repo/asset")]
    public void CreateRequest_DirectGitHub_UsesOnlyGitHubToken(string url)
    {
        using var request = UpdateInstaller.CreateRequest(url, Tokens(), true);

        Assert.AreEqual("Bearer", request.Headers.Authorization?.Scheme);
        Assert.AreEqual("github-test-token", request.Headers.Authorization?.Parameter);
        Assert.IsFalse(request.Headers.Contains("PRIVATE-TOKEN"));
    }

    [TestMethod]
    [DataRow("https://mirror.example/https://github.com/org/repo/asset", false)]
    [DataRow("https://github.com/https://github.com/org/repo/asset", false)]
    [DataRow("https://api.github.com/mirror/asset", false)]
    [DataRow("https://gitlab.com/mirror/asset", false)]
    [DataRow("https://github.com.evil.example/asset", true)]
    [DataRow("https://evil.example/github.com/asset", true)]
    [DataRow("https://github.com@evil.example/asset", true)]
    [DataRow("https://user@github.com/asset", true)]
    [DataRow("https://github.com:8443/asset", true)]
    [DataRow("https://uploads.github.com/asset", true)]
    [DataRow("http://github.com/asset", true)]
    [DataRow("https://release-assets.githubusercontent.com/asset", true)]
    public void CreateRequest_MirrorOrUntrustedAddress_SendsNoToken(string url, bool original)
    {
        using var request = UpdateInstaller.CreateRequest(url, Tokens(), original);

        Assert.IsNull(request.Headers.Authorization);
        Assert.IsFalse(request.Headers.Contains("PRIVATE-TOKEN"));
    }

    [TestMethod]
    public void CreateRequest_GitLab_UsesOnlyGitLabToken()
    {
        using var request = UpdateInstaller.CreateRequest("https://gitlab.com/project/asset", Tokens(), true);

        Assert.IsNull(request.Headers.Authorization);
        Assert.AreEqual("gitlab-test-token", request.Headers.GetValues("PRIVATE-TOKEN").Single());
    }

    [TestMethod]
    [DataRow("https://github.com/asset")]
    [DataRow("https://gitlab.com/asset")]
    public void CreateRequest_BlankToken_IsAnonymous(string url)
    {
        using var request = UpdateInstaller.CreateRequest(url,
            new UserSettings { GitHubUpdateToken = "  ", GitLabUpdateToken = "  " }, true);

        Assert.IsNull(request.Headers.Authorization);
        Assert.IsFalse(request.Headers.Contains("PRIVATE-TOKEN"));
    }

    private static UserSettings Tokens() => new()
    {
        GitHubUpdateToken = " github-test-token ",
        GitLabUpdateToken = " gitlab-test-token ",
    };
}
