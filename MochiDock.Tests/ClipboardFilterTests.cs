using MochiDock.Core;

namespace MochiDock.Tests;

public class ClipboardFilterTests
{
    [Theory]
    [InlineData("March invoice #42", "invoice march", true)]     // every word, any order, ignoring case
    [InlineData("March invoice #42", "invoice april", false)]
    [InlineData("line one\r\nline two", "one two", true)]       // words on different lines
    [InlineData("anything", "", true)]
    [InlineData("anything", "   ", true)]
    [InlineData("anything", null, true)]
    [InlineData("", "x", false)]
    [InlineData(null, "x", false)]
    public void SearchMatchesEveryWord(string? text, string? query, bool expected) =>
        Assert.Equal(expected, ClipboardFilter.Matches(text, false, query, ClipboardFilterKind.All));

    [Fact]
    public void PinnedKindKeepsOnlyPinnedItems()
    {
        Assert.True(ClipboardFilter.Matches("a", true, null, ClipboardFilterKind.Pinned));
        Assert.False(ClipboardFilter.Matches("a", false, null, ClipboardFilterKind.Pinned));
        Assert.False(ClipboardFilter.Matches("abc", true, "xyz", ClipboardFilterKind.Pinned));   // the search still applies
    }

    [Theory]
    [InlineData("https://example.com/a?b=1", true)]
    [InlineData("  http://example.org  ", true)]
    [InlineData("www.example.com/path", true)]
    [InlineData("see https://example.com for details", false)]   // a sentence, not a link
    [InlineData("ftp://example.com/file", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("https://localhost", false)]
    [InlineData("example.com", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsLinkAcceptsOnlyASingleWebAddress(string? text, bool expected) =>
        Assert.Equal(expected, ClipboardFilter.IsLink(text));

    [Fact]
    public void LinksKindCombinesWithSearch()
    {
        Assert.True(ClipboardFilter.Matches("https://github.com/x", false, "github", ClipboardFilterKind.Links));
        Assert.False(ClipboardFilter.Matches("https://github.com/x", false, "gitlab", ClipboardFilterKind.Links));
        Assert.False(ClipboardFilter.Matches("github notes", false, "github", ClipboardFilterKind.Links));
    }

    [Theory]
    [InlineData(0, null, ClipboardFilterKind.All, "Nothing copied yet")]
    [InlineData(0, "x", ClipboardFilterKind.Links, "Nothing copied yet")]
    [InlineData(3, "x", ClipboardFilterKind.All, "No copied items match")]
    [InlineData(3, null, ClipboardFilterKind.Pinned, "No copied items match")]
    [InlineData(3, null, ClipboardFilterKind.All, "")]
    public void EmptyTextTellsNothingCopiedFromNoMatch(int total, string? query, ClipboardFilterKind kind, string expected) =>
        Assert.Equal(expected, ClipboardFilter.EmptyText(total, query, kind));

    [Fact]
    public void KindsListsEveryKindOnce() =>
        Assert.Equal(Enum.GetValues<ClipboardFilterKind>(), ClipboardFilter.Kinds.Select(k => k.Kind));
}
