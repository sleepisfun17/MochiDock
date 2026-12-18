using MochiDock.Core;

public class MascotHabitsTests
{
    [Theory]
    [InlineData(0.0, 20)]
    [InlineData(0.5, 40)]
    [InlineData(1.0, 60)]
    [InlineData(-2.0, 20)]
    [InlineData(9.0, 60)]
    [InlineData(double.NaN, 40)]
    public void DelayIsTwentyToSixtySecondsClamped(double unit, double seconds) =>
        Assert.Equal(seconds, MascotHabits.NextDelay(unit).TotalSeconds, 6);

    [Theory]
    [InlineData(MascotKind.Mochi)]
    [InlineData(MascotKind.MatchaMochi)]
    [InlineData(MascotKind.HojichaMochi)]
    public void TheMochiKindsHaveCalmHabits(MascotKind kind)
    {
        Assert.Equal(new[] { MascotHabit.SoftBreathe, MascotHabit.HeadTilt, MascotHabit.DoubleBlink, MascotHabit.Wave }, MascotHabits.For(kind));
        Assert.Equal(MascotHabit.SoftBreathe, MascotHabits.Pick(kind, 0.1));
        Assert.Equal(MascotHabit.HeadTilt, MascotHabits.Pick(kind, 0.3));
        Assert.Equal(MascotHabit.DoubleBlink, MascotHabits.Pick(kind, 0.6));
        Assert.Equal(MascotHabit.Wave, MascotHabits.Pick(kind, 0.9));
    }

    [Fact]
    public void EyesOnlyHasMinimalHabits()
    {
        Assert.Equal(new[] { MascotHabit.DoubleBlink, MascotHabit.HeadTilt }, MascotHabits.For(MascotKind.EyesOnly));
    }

    [Fact]
    public void EachAnimalHasItsOwnHabits()
    {
        Assert.Equal(new[] { MascotHabit.FlipperFlap, MascotHabit.HeadTilt, MascotHabit.Hop }, MascotHabits.For(MascotKind.PenguinMochi));
        Assert.Equal(new[] { MascotHabit.EarFlop, MascotHabit.NoseTwitch, MascotHabit.HeadTilt }, MascotHabits.For(MascotKind.Usagi));
        Assert.Equal(new[] { MascotHabit.EarFlick, MascotHabit.HeadTilt }, MascotHabits.For(MascotKind.Shiba));
        Assert.Equal(new[] { MascotHabit.EarTwitch, MascotHabit.HeadTilt }, MascotHabits.For(MascotKind.Kuma));
        Assert.Equal(new[] { MascotHabit.EarFlick, MascotHabit.StaticCrackle }, MascotHabits.For(MascotKind.Kuro));
        Assert.Equal(new[] { MascotHabit.EarFlick }, MascotHabits.For(MascotKind.Shiro));
        Assert.Equal(MascotHabit.StaticCrackle, MascotHabits.Pick(MascotKind.Kuro, 0.99));
        Assert.Equal(MascotHabit.EarFlick, MascotHabits.Pick(MascotKind.Shiro, 0.99));
    }

    [Theory]
    [InlineData(0.0, MascotHabit.FlipperFlap)]
    [InlineData(0.34, MascotHabit.HeadTilt)]
    [InlineData(0.99, MascotHabit.Hop)]
    [InlineData(1.0, MascotHabit.Hop)]
    [InlineData(double.NaN, MascotHabit.HeadTilt)]
    public void PickSpreadsEvenlyAndStaysInRange(double unit, MascotHabit expected) =>
        Assert.Equal(expected, MascotHabits.Pick(MascotKind.PenguinMochi, unit));

    [Theory]
    [InlineData(MascotMood.Idle)]
    [InlineData(MascotMood.Waiting)]
    [InlineData(MascotMood.Happy)]
    [InlineData(MascotMood.Coffee)]
    [InlineData(MascotMood.Eating)]
    [InlineData(MascotMood.Proud)]
    [InlineData(MascotMood.Birthday)]
    public void ActsWhenRelaxed(MascotMood mood) => Assert.True(MascotHabits.CanAct(mood));

    [Theory]
    [InlineData(MascotMood.Sleeping)]
    [InlineData(MascotMood.Music)]
    [InlineData(MascotMood.Cheering)]
    [InlineData(MascotMood.Excited)]
    [InlineData(MascotMood.Victory)]
    [InlineData(MascotMood.Focused)]
    [InlineData(MascotMood.Meeting)]
    [InlineData(MascotMood.Freezing)]
    [InlineData(MascotMood.Hot)]
    [InlineData(MascotMood.Angry)]
    [InlineData(MascotMood.Defeat)]
    [InlineData(MascotMood.Dizzy)]
    public void StaysStillOtherwise(MascotMood mood) => Assert.False(MascotHabits.CanAct(mood));
}
