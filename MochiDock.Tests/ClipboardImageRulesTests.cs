using MochiDock.Core;
using MochiDock.Models;

namespace MochiDock.Tests;

public class ClipboardImageRulesTests
{
    [Fact]
    public void TheOldestUnpinnedImageGoesFirst()
    {
        var items = Enumerable.Repeat((1000, false), ClipboardPolicy.MaxImages).Append((0, false)).ToList();
        Assert.Equal(-1, ClipboardPolicy.ImageToRemove(items));                 // ten images and a text
        items.Insert(0, (1000, false));
        Assert.Equal(ClipboardPolicy.MaxImages, ClipboardPolicy.ImageToRemove(items));   // not the text after it
        items[ClipboardPolicy.MaxImages] = (1000, true);
        Assert.Equal(ClipboardPolicy.MaxImages - 1, ClipboardPolicy.ImageToRemove(items));
        Assert.Equal(-1, ClipboardPolicy.ImageToRemove(Enumerable.Repeat((1000, true), 12).ToList()));
        Assert.Equal(3, ClipboardPolicy.ImageToRemove(Enumerable.Repeat((39_000_000, false), 4).ToList()));   // few, but too much memory
        Assert.False(ClipboardPolicy.IsUsableImage(1, 1));
        Assert.False(ClipboardPolicy.IsUsableImage(60_000, 60_000));
        Assert.True(ClipboardPolicy.IsUsableImage(7680, 4320));
    }

    [Fact]
    public void AnImageIsFoundByItsKindAndByTheTextReadInIt()
    {
        var item = new ClipboardHistoryItem { ImagePng = [1], ImageWidth = 1920, ImageHeight = 1080 };
        Assert.Equal("Image 1920 × 1080", item.PreviewText);
        Assert.False(item.CanExpand);
        Assert.True(ClipboardFilter.Matches(item.SearchText, false, "image 1920", ClipboardFilterKind.Images, item.IsImage));
        Assert.False(ClipboardFilter.Matches(item.SearchText, false, "invoice", ClipboardFilterKind.All, item.IsImage));
        item.SetReadText("Invoice #42");
        Assert.True(ClipboardFilter.Matches(item.SearchText, false, "invoice", ClipboardFilterKind.All, item.IsImage));
        Assert.False(ClipboardFilter.Matches("image", false, null, ClipboardFilterKind.Images));
        Assert.False(new AppSettings().KeepClipboardImages);
    }

    [Fact]
    public void WordsAreJoinedTheWayTheirScriptIsWritten()
    {
        Assert.Equal("Total: 42\nThank you", OcrText.Join([["Total:", "42"], [], ["Thank", "you"]]));
        Assert.Equal("東京都は晴れ", OcrText.Join([["東", "京", "都", "は", "晴れ"]]));
        Assert.Equal("東京 Tower 2026", OcrText.Join([["東", "京", "Tower", "2026"]]));
        Assert.Equal("안녕 하세요", OcrText.Join([["안녕", "하세요"]]));
        Assert.Equal("", OcrText.Join([]));
    }

    [Fact]
    public void AnotherLanguageIsUsedOnlyForEastAsianText()
    {
        Assert.Equal("今日は晴れ", OcrText.Choose("4 B IA H*ltl", ["今日は晴れ"]));
        Assert.Equal("Hello world", OcrText.Choose("Hello world", ["Hello wor日d"]));
        Assert.Equal("今日は晴れ", OcrText.Choose("今日は晴れ", ["今曰は睛れ"]));
        Assert.Equal("", OcrText.Choose("", [""]));
    }
}
