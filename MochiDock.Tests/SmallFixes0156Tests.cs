using MochiDock.Core;

public class ClipboardRepeatTests
{
    [Fact]
    public void ARepeatIsIgnoredOnlyWhileItIsStillListed()
    {
        Assert.True(ClipboardPolicy.IsListedRepeat("a", "a", ["b", "a"]));
        Assert.False(ClipboardPolicy.IsListedRepeat("a", "a", ["b"]));   // deleted from the list, then copied again
        Assert.False(ClipboardPolicy.IsListedRepeat("a", "b", ["a"]));   // an older entry moves to the top
    }
}

public class MediaAppNameTests
{
    [Theory]
    [InlineData("F0DC299D809B9700", true)]
    [InlineData("308046B0AF4A39CB", true)]
    [InlineData("Spotify.exe", false)]
    [InlineData("Chrome", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void RecognizesFirefoxInstallHashes(string? id, bool expected) => Assert.Equal(expected, MediaAppName.IsMozillaHash(id));

    [Theory]
    [InlineData(@"C:\Program Files\Zen Browser", "Zen Browser")]
    [InlineData(@"C:\Program Files\Mozilla Firefox\", "Firefox")]
    [InlineData(@"C:\", "Browser")]
    [InlineData("", "Browser")]
    public void NamesTheBrowserAfterItsFolder(string folder, string expected) => Assert.Equal(expected, MediaAppName.FromInstallFolder(folder));
}
