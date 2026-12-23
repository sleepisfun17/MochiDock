using MochiDock.Core;

namespace MochiDock.Tests;

public sealed class OtherDisplaysTests
{
    private sealed class Monitor { public uint? Brightness = 70; public bool? On = true; public bool IgnoresOnce; public bool RefusesOff; }

    private sealed class Fake : IDisplayCommands
    {
        public readonly Dictionary<string, Monitor> All = [];
        public IReadOnlyList<DisplayChange> Saved = [];
        public bool SaveWorks = true;
        public int Writes;
        public OtherDisplays Displays => new(this, () => Saved, changes => { if (SaveWorks) Saved = changes; return SaveWorks; });

        public IReadOnlyList<string> Others() => [.. All.Keys];
        public uint? Brightness(string id) => All.TryGetValue(id, out var m) && m.On != false ? m.Brightness : null;
        public bool? IsOn(string id) => All.TryGetValue(id, out var m) ? m.On : null;
        public bool SetBrightness(string id, uint value)
        {
            Assert.Contains(Saved, c => c.Id == id);   // never touched before it is saved
            Writes++;
            if (!All.TryGetValue(id, out var m) || m.Brightness == null) return false;
            m.Brightness = value;
            return true;
        }
        public bool SetPower(string id, bool on)
        {
            Assert.Contains(Saved, c => c.Id == id);
            Writes++;
            if (!All.TryGetValue(id, out var m) || (!on && m.RefusesOff)) return false;
            if (on && m.IgnoresOnce) { m.IgnoresOnce = false; return true; }
            m.On = on;
            return true;
        }
    }

    private static Fake With(params (string Id, Monitor Monitor)[] monitors)
    {
        var fake = new Fake();
        foreach (var (id, monitor) in monitors) fake.All[id] = monitor;
        return fake;
    }

    private static bool RestoreAll(Fake fake, bool afterRestart = false)
    {
        for (int i = 0; i < 5; i++) if (fake.Displays.Restore(afterRestart)) return true;
        return false;
    }

    [Theory]
    [InlineData("dim", OtherDisplaysMode.Dim)]
    [InlineData(" Off ", OtherDisplaysMode.Off)]
    [InlineData("7", OtherDisplaysMode.Black)]
    [InlineData("", OtherDisplaysMode.Black)]
    [InlineData(null, OtherDisplaysMode.Black)]
    public void AnUnknownModeIsBlack(string? value, OtherDisplaysMode expected) => Assert.Equal(expected, OtherDisplays.ParseMode(value));

    [Fact]
    public void BlackTouchesNothing()
    {
        var fake = With(("a", new()));
        Assert.Empty(fake.Displays.Apply(OtherDisplaysMode.Black));
        Assert.Equal(0, fake.Writes);
    }

    [Fact]
    public void DimmingGivesTheBrightnessBack()
    {
        var fake = With(("a", new() { Brightness = 35 }));
        Assert.Equal([OtherDisplayResult.Dimmed], fake.Displays.Apply(OtherDisplaysMode.Dim));
        Assert.Equal(0u, fake.All["a"].Brightness);
        Assert.True(RestoreAll(fake));
        Assert.Equal(35u, fake.All["a"].Brightness);
        Assert.Empty(fake.Saved);
    }

    [Fact]
    public void EachDisplayDoesTheNextBestThing()
    {
        var fake = With(("off", new()), ("no-power", new() { On = null }), ("refuses", new() { RefusesOff = true }), ("laptop", new() { On = null, Brightness = null }));
        Assert.Equal([OtherDisplayResult.Off, OtherDisplayResult.Dimmed, OtherDisplayResult.Dimmed, OtherDisplayResult.Black], fake.Displays.Apply(OtherDisplaysMode.Off));
        Assert.Equal(70u, fake.All["off"].Brightness);
        Assert.False(fake.All["off"].On);
    }

    [Fact]
    public void ADisplayThatIsSlowToWakeIsAskedAgain()
    {
        var fake = With(("a", new() { IgnoresOnce = true }));
        fake.Displays.Apply(OtherDisplaysMode.Off);
        Assert.False(fake.Displays.Restore());
        Assert.NotEmpty(fake.Saved);
        Assert.True(RestoreAll(fake));
        Assert.True(fake.All["a"].On);
    }

    [Fact]
    public void ASecondLockBeforeTheFirstIsUndoneKeepsTheUsersBrightness()
    {
        var fake = With(("a", new() { Brightness = 80 }));
        fake.Displays.Apply(OtherDisplaysMode.Dim);
        fake.Displays.Apply(OtherDisplaysMode.Dim);
        fake.Displays.Apply(OtherDisplaysMode.Off);
        Assert.True(RestoreAll(fake));
        Assert.Equal((80u, true), (fake.All["a"].Brightness!.Value, fake.All["a"].On!.Value));
    }

    [Fact]
    public void AfterARestartABrightnessTheUserChangedStays()
    {
        var fake = With(("a", new()), ("b", new() { Brightness = 60 }));
        fake.Displays.Apply(OtherDisplaysMode.Dim);
        fake.All["a"].Brightness = 25;
        Assert.True(RestoreAll(fake, afterRestart: true));
        Assert.Equal((25u, 60u), (fake.All["a"].Brightness!.Value, fake.All["b"].Brightness!.Value));
    }

    [Fact]
    public void AMissingDisplayWaitsForTheNextStart()
    {
        var fake = With(("a", new()));
        fake.Displays.Apply(OtherDisplaysMode.Off);
        var gone = fake.All["a"];
        fake.All.Clear();
        Assert.False(RestoreAll(fake));
        fake.All["a"] = gone;
        Assert.True(RestoreAll(fake, afterRestart: true));
        Assert.True(gone.On);
    }

    [Fact]
    public void NothingIsTouchedWhenItCannotBeSaved()
    {
        var fake = With(("a", new()));
        fake.SaveWorks = false;
        Assert.Equal([OtherDisplayResult.Black], fake.Displays.Apply(OtherDisplaysMode.Off));
        Assert.Equal(0, fake.Writes);
    }

    [Fact]
    public void TheTestSaysWhatHappened()
    {
        Assert.Equal("There is no other display to test.", OtherDisplays.TestText([], false, true));
        Assert.Equal("1 switched off, 2 dimmed.", OtherDisplays.TestText([OtherDisplayResult.Dimmed, OtherDisplayResult.Off, OtherDisplayResult.Dimmed], false, true));
        Assert.Contains("power button", OtherDisplays.TestText([OtherDisplayResult.Off], false, false));
        Assert.Contains("unplugged", OtherDisplays.TestText([OtherDisplayResult.Off], true, true));
    }
}
