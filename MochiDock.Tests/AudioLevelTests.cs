using MochiDock.Core;

namespace MochiDock.Tests;

public class AudioLevelTests
{
    [Theory]
    [InlineData(0f, 0)]
    [InlineData(-1f, 0)]
    [InlineData(float.NaN, 0)]
    [InlineData(float.PositiveInfinity, 0)]
    [InlineData(0.001f, 0)]     // -60 dB, not heard
    [InlineData(0.1f, 0.6)]     // -20 dB
    [InlineData(1f, 1)]
    [InlineData(1.5f, 1)]
    public void PeakBecomesALengthInDecibels(float peak, double length) => Assert.Equal(length, AudioLevel.FromPeak(peak), 3);

    [Fact]
    public void AQuietSoundStillShows() => Assert.InRange(AudioLevel.FromPeak(0.0032f), 0.04, 0.05);

    [Fact]
    public void TheBarRisesAtOnceAndFallsSlowlyToNothing()
    {
        double level = AudioLevel.Next(0, 1f);
        Assert.Equal(1, level);
        level = AudioLevel.Next(level, 0);
        Assert.Equal(1 - AudioLevel.Fall, level, 6);
        for (int i = 0; i < 20; i++) level = AudioLevel.Next(level, 0);
        Assert.Equal(0, level);
    }

    [Fact]
    public void WithoutAnimationsTheBarIsThereOrNot()
    {
        Assert.Equal(1, AudioLevel.Still(0.05));
        Assert.Equal(0, AudioLevel.Still(0));
    }
}
