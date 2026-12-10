using System.Xml.Linq;

// The capsule's second line (the romanized reading of a lyric) must scroll like the lyric line above it, not be trimmed with "…".
public class CapsuleRomajiLineTests
{
    static readonly XNamespace W = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";
    static readonly XNamespace C = "clr-namespace:MochiDock.Controls";

    static XElement Window() => XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Fixtures", "MainWindow.xaml")).Root!;

    static XElement Named(string name) =>
        Window().Descendants(C + "MarqueeTextBlock").Single(e => (string?)e.Attribute(X + "Name") == name);

    [Fact]
    public void RomajiLineIsAPacedMarqueeLikeTheLyricLine()
    {
        var romaji = Named("CapsuleRomajiMarquee");
        var lyric = Named("CapsuleMarquee");
        Assert.Equal("{Binding CurrentLyricRomaji}", (string?)romaji.Attribute("Text"));
        foreach (var shared in new[] { "PaceSeconds", "ScrollSpeed", "EnableScrolling" })
            Assert.Equal((string?)lyric.Attribute(shared), (string?)romaji.Attribute(shared));
        Assert.Equal("{Binding CompactLineSeconds}", (string?)romaji.Attribute("PaceSeconds"));
        // Only the lyric line decides when the capsule cycles on.
        Assert.Null(romaji.Attribute("RaiseCycleCompleted"));
        Assert.Null(romaji.Attribute("CycleCompleted"));
        Assert.Contains("HasCompactLyricRomaji", (string?)romaji.Attribute("Visibility"));
    }

    [Fact]
    public void CapsuleNoLongerTrimsTheRomajiReading()
    {
        Assert.DoesNotContain(Window().Descendants(W + "TextBlock"),
            t => ((string?)t.Attribute("Text"))?.Contains("CurrentLyricRomaji") == true);
    }
}
