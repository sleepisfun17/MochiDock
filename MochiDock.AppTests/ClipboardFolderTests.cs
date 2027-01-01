using System.IO;
using MochiDock.Core;
using MochiDock.Services;
using Xunit;

namespace MochiDock.AppTests;

public sealed class ClipboardFolderTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("mochidock-clip").FullName;
    private DateTimeOffset _now = new(2027, 1, 1, 3, 0, 0, TimeSpan.Zero);
    public void Dispose() => Directory.Delete(_dir, true);

    private void Phone(string id, string text, int minutesAgo = 0, string extra = "") => File.WriteAllText(Path.Combine(_dir, "MochiDock-clip-Phone.json"),
        $$"""{"Format":"MochiDock-clip/1","From":"Phone","Id":"{{id}}","At":{{_now.AddMinutes(-minutesAgo).ToUnixTimeMilliseconds()}},"Text":"{{text}}"{{extra}}}""");

    [Fact]
    public void TakesEachTextOnceAndNotWhatWasThereBefore()
    {
        Phone("a", "old");
        var pc = new ClipboardFolder("one", () => _now);
        Assert.Null(pc.Look(_dir));
        Assert.Null(pc.Look(_dir));
        Phone("b", "日本 é");
        Assert.Equal("日本 é", pc.Look(_dir)!.Text);
        Assert.Null(pc.Look(_dir));
        Phone("c", "late", minutesAgo: 11);
        Assert.Null(pc.Look(_dir));
    }

    [Fact]
    public void WhatGoesToThePhoneIsNotTakenByAnotherPcAndDoesNotStay()
    {
        var one = new ClipboardFolder("one", () => _now);
        var two = new ClipboardFolder("two", () => _now);
        one.Look(_dir); two.Look(_dir);
        Assert.True(one.Send(_dir, "for the phone"));
        string file = Path.Combine(_dir, ClipboardLink.FileName("one"));
        Assert.True(ClipboardLink.Parse(File.ReadAllText(file))!.ToPhone);
        Assert.Null(two.Look(_dir)); Assert.Null(one.Look(_dir));
        _now = new DateTimeOffset(File.GetLastWriteTimeUtc(file), TimeSpan.Zero).AddMinutes(11);
        two.Look(_dir); Assert.True(File.Exists(file));
        one.Look(_dir); Assert.False(File.Exists(file));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("""{"Format":"other","From":"x","Id":"a","At":1,"Text":"t"}""")]
    [InlineData("""{"Format":"MochiDock-clip/1","From":"x","Id":"a","At":"1","Text":"t"}""")]
    [InlineData("""{"Format":"MochiDock-clip/1","From":"x","Id":"a","At":9223372036854775807,"Text":"t"}""")]
    [InlineData("""{"Format":"MochiDock-clip/1","From":"x","Id":"a","At":1,"Text":""}""")]
    public void UnreadableFilesAreNoText(string text) => Assert.Null(ClipboardLink.Parse(text));

    [Fact]
    public void AFolderThatIsGoneIsNoError()
    {
        var pc = new ClipboardFolder("one", () => _now);
        Assert.Null(pc.Look(Path.Combine(_dir, "gone"))); Assert.False(pc.Send(Path.Combine(_dir, "gone"), "x"));
        Assert.False(new MochiDock.Models.AppSettings().EnableClipboardLink);
    }
}
