using System;
using MochiDock.Core;

public class MascotLivelinessTests
{
    [Theory]
    [InlineData(0.0, 8)]
    [InlineData(0.5, 13)]
    [InlineData(1.0, 18)]
    [InlineData(-1.0, 8)]
    [InlineData(5.0, 18)]
    [InlineData(double.NaN, 13)]
    public void IdleGazeDelayIsClamped(double unit, double seconds) =>
        Assert.Equal(seconds, MascotIdleGaze.NextDelay(unit).TotalSeconds, 6);

    [Fact]
    public void IdleGazeOnlyRunsOnIdleAndStaysInBounds()
    {
        Assert.True(MascotIdleGaze.CanLookAround(MascotMood.Idle));
        Assert.False(MascotIdleGaze.CanLookAround(MascotMood.Waiting));
        Assert.False(MascotIdleGaze.CanLookAround(MascotMood.Sleeping));
        Assert.False(MascotIdleGaze.CanLookAround(MascotMood.Focused));
        Assert.False(MascotIdleGaze.CanLookAround(MascotMood.Music));

        for (double u = 0; u <= 1.0; u += 0.1)
        {
            var (x, y) = MascotIdleGaze.PickOffset(u);
            Assert.True(Math.Sqrt(x * x + y * y) <= 2.2);
        }
    }

    [Fact]
    public void PettingWarmthEscalatesBeforeDizzy()
    {
        var tracker = new PettingTracker();
        var t = new DateTime(2026, 12, 18, 12, 0, 0);

        Assert.Equal(PetWarmth.Normal, tracker.Warmth(t));
        tracker.Register(t);
        tracker.Register(t.AddMilliseconds(200));
        Assert.Equal(PetWarmth.Normal, tracker.Warmth(t.AddMilliseconds(200)));

        tracker.Register(t.AddMilliseconds(400));
        Assert.Equal(PetWarmth.Delighted, tracker.Warmth(t.AddMilliseconds(400)));

        tracker.Register(t.AddMilliseconds(600));
        tracker.Register(t.AddMilliseconds(800));
        tracker.Register(t.AddMilliseconds(1000));
        Assert.Equal(PetWarmth.AlmostDizzy, tracker.Warmth(t.AddMilliseconds(1000)));

        tracker.Register(t.AddMilliseconds(1200));
        Assert.True(tracker.Register(t.AddMilliseconds(1400)));
        Assert.Equal(PetWarmth.Dizzy, tracker.Warmth(t.AddMilliseconds(1400)));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(10, -4.5)]
    [InlineData(-10, 4.5)]
    [InlineData(100, -12.0)]
    [InlineData(-100, 12.0)]
    [InlineData(double.NaN, 0)]
    [InlineData(double.PositiveInfinity, 0)]
    public void CompanionDragTiltIsOppositeAndClamped(double deltaX, double expected) =>
        Assert.Equal(expected, DesktopCompanion.DragTiltAngle(deltaX), 6);

    [Fact]
    public void DrowsyTriggersBetweenEightAndTenMinutesOrWhenYawning()
    {
        Assert.False(MascotTriggers.IsDrowsy(TimeSpan.FromMinutes(7), MascotMood.Idle));
        Assert.True(MascotTriggers.IsDrowsy(TimeSpan.FromMinutes(8), MascotMood.Idle));
        Assert.True(MascotTriggers.IsDrowsy(TimeSpan.FromMinutes(9), MascotMood.Waiting));
        Assert.False(MascotTriggers.IsDrowsy(TimeSpan.FromMinutes(10), MascotMood.Idle));
        Assert.False(MascotTriggers.IsDrowsy(TimeSpan.FromMinutes(9), MascotMood.Music));
        Assert.False(MascotTriggers.IsDrowsy(TimeSpan.FromMinutes(9), MascotMood.Focused));
        Assert.True(MascotTriggers.IsDrowsy(TimeSpan.Zero, MascotMood.Yawning));
    }

    [Fact]
    public void AudioPulseSmoothsAttackDecayAndClamps()
    {
        var pulse = new MascotAudioPulse();
        var silent = pulse.Step(0);
        Assert.False(silent.Active);
        Assert.Equal(0, silent.OffsetY);
        Assert.Equal(1.0, silent.ScaleX);

        var hit = pulse.Step(1.0);
        Assert.True(hit.Active);
        Assert.True(hit.OffsetY < 0);
        Assert.True(hit.ScaleX > 1.0);
        Assert.True(hit.ScaleY < 1.0);

        var decayed = pulse.Step(0);
        Assert.True(decayed.OffsetY > hit.OffsetY);

        var invalid = pulse.Step(double.NaN);
        Assert.True(double.IsFinite(invalid.OffsetY));

        pulse.Reset();
        Assert.Equal(0, pulse.Level);
    }
}
