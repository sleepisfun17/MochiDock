using MochiDock.Core;
using Xunit;

namespace MochiDock.Tests;

public sealed class VolumePopupScrollerTests
{
    /// <summary>A PC whose volume keys move by 3 and take one wait to act, mute at 0 and unmute on the way up, like Windows.</summary>
    private sealed class FakePc
    {
        public float Level = 15;
        public bool Muted, KeysWork = true;
        public long Now = 1000;
        public readonly List<string> Keys = [];
        private Action? _key;
        private TaskCompletionSource _hold = new();
        public readonly VolumePopupScroller Scroller;

        public FakePc() => Scroller = new(() => Level, () => Muted, v => Level = v, Press, () => Now, _ => WaitAsync());

        private void Press(bool up)
        {
            Keys.Add(up ? "up" : "down");
            if (!KeysWork) return;
            _key = () =>
            {
                Level = Math.Clamp(Level + (up ? 3 : -3), 0, 100);
                if (up) Muted = false; else if (Level == 0) Muted = true;
            };
        }

        // Time stands still until Settle lets the wait finish; every wait then takes 20 ms and lets a pressed key act.
        private async Task WaitAsync()
        {
            await _hold.Task;
            Now += 20;
            _key?.Invoke();
            _key = null;
        }

        public async Task Settle()
        {
            _hold.SetResult();
            await Scroller.Settled;
            _hold = new();
        }
    }

    [Theory]
    [InlineData(15, 5, 20, "up")]
    [InlineData(15, -5, 10, "down")]
    [InlineData(15, 1, 16, "up")]
    [InlineData(99, 5, 100, "up")]
    [InlineData(5, -5, 0, "up")]
    [InlineData(2, -1, 1, "up")]
    public async Task OneKeyOpensThePopupAndTheLevelIsExact(float from, float delta, float to, string key)
    {
        var pc = new FakePc { Level = from };
        Assert.Equal(to, pc.Scroller.Scroll(delta));
        Assert.True(pc.Scroller.IsPending);
        await pc.Settle();
        Assert.Equal(to, pc.Level);
        Assert.False(pc.Muted);
        Assert.Equal([key], pc.Keys);
    }

    [Theory]
    [InlineData(0, -5)]
    [InlineData(100, 5)]
    public void NothingToChangePressesNoKey(float level, float delta)
    {
        var pc = new FakePc { Level = level };
        Assert.Equal(level, pc.Scroller.Scroll(delta));
        Assert.Empty(pc.Keys);
    }

    [Fact]
    public void MutedSpeakersStayMuted()
    {
        var pc = new FakePc { Muted = true };
        Assert.Equal(20, pc.Scroller.Scroll(5));
        Assert.Equal(20, pc.Level);
        Assert.True(pc.Muted);
        Assert.Empty(pc.Keys);
    }

    [Fact]
    public async Task AFastScrollCountsEveryNotchAndRepeatsTheKeyOnlyToKeepThePopup()
    {
        var pc = new FakePc();
        pc.Scroller.Scroll(5);
        Assert.Equal(25, pc.Scroller.Scroll(5));
        await pc.Settle();
        Assert.Equal(25, pc.Level);
        Assert.Equal(30, pc.Scroller.Scroll(5));
        Assert.Single(pc.Keys);

        pc.Now += VolumePopupScroller.KeyEveryMs;
        pc.Scroller.Scroll(-5);
        await pc.Settle();
        Assert.Equal(25, pc.Level);
        Assert.Equal(["up", "down"], pc.Keys);
    }

    [Fact]
    public async Task AKeyThatDoesNothingStillGivesTheExactLevel()
    {
        var pc = new FakePc { KeysWork = false };
        pc.Scroller.Scroll(5);
        await pc.Settle();
        Assert.Equal(20, pc.Level);
    }
}
