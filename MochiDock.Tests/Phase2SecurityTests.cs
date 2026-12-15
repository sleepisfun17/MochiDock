using MochiDock.Core;
using Xunit;

namespace MochiDock.Tests;

public sealed class Phase2SecurityTests
{
    [Theory]
    [InlineData("https://github.com/sleepisfun17/MochiDock/releases/tag/v1.0.0", true)]
    [InlineData("https://github.com/sleepisfun17/MochiDock/releases/../../../attacker/repo/releases/tag/v1.0.0", false)]
    [InlineData("http://github.com/sleepisfun17/MochiDock/releases/tag/v1.0.0", false)]
    public void UpdateFeed_RejectsDotSegmentTraversalInReleaseUrl(string url, bool expected)
    {
        Assert.Equal(expected, UpdateFeed.IsTrustedReleaseUrl(url));
    }

    [Theory]
    [InlineData("https://github.com/sleepisfun17/MochiDock/releases/download/v1.0.0/MochiDock-Setup-1.0.0.exe", "MochiDock-Setup-1.0.0.exe", true)]
    [InlineData("https://github.com/sleepisfun17/MochiDock/releases/download/../../../attacker/repo/releases/download/v1/MochiDock-Setup-1.0.0.exe", "MochiDock-Setup-1.0.0.exe", false)]
    public void UpdateFeed_RejectsDotSegmentTraversalInDownloadUrl(string url, string fileName, bool expected)
    {
        Assert.Equal(expected, UpdateFeed.IsTrustedDownloadUrl(url, fileName));
    }

    [Theory]
    [InlineData("https://example.com/?q=\\")]
    [InlineData("mailto:user@example.com\\")]
    public void ShellLaunchPolicy_NeverReturnsTrailingBackslashInUri(string uri)
    {
        if (ShellLaunchPolicy.TryNormalizeUri(uri, out var normalized))
            Assert.False(normalized.Value.EndsWith('\\'));
    }

    [Theory]
    [InlineData("App\\Name")]
    [InlineData("App Name")]
    public void ShellLaunchPolicy_RejectsBackslashAndWhitespaceInAppsFolder(string aumid)
    {
        Assert.Null(ShellLaunchPolicy.AppsFolderArguments(aumid));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("relative\\path")]
    public void OutlookHelperLocator_RejectsEmptyOrRelativeDirectory(string dir)
    {
        Assert.Null(OutlookHelperLocator.Find(dir, _ => true));
    }
}
