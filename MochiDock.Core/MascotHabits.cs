using System;

namespace MochiDock.Core;

/// <summary>A small idle habit an animal mascot plays now and then, on its own: one short movement, never a loop.</summary>
public enum MascotHabit
{
    None,
    /// <summary>Pengu flaps both flippers twice.</summary>
    FlipperFlap,
    /// <summary>The head tilts to one side and back.</summary>
    HeadTilt,
    /// <summary>Pengu hops once in place.</summary>
    Hop,
    /// <summary>Usagi lets one ear flop down and springs it back.</summary>
    EarFlop,
    /// <summary>Usagi twitches her nose.</summary>
    NoseTwitch,
    /// <summary>Shiba, Kuro or Shiro flicks one ear.</summary>
    EarFlick,
    /// <summary>Kuma twitches one round ear.</summary>
    EarTwitch,
    /// <summary>Kuro, the electric cat, crackles: his glow and outline flicker like static.</summary>
    StaticCrackle,
    /// <summary>A calm, one-shot mochi squish-breathe for the round Mochi forms.</summary>
    SoftBreathe,
    /// <summary>Two quick blinks in a row.</summary>
    DoubleBlink,
    /// <summary>Right stubby paw pops out and waves twice.</summary>
    Wave,
}

/// <summary>
/// When and which idle habit an animal mascot plays (Pengu, Usagi, Shiba, Kuma, and the cats' ear flick (plus Kuro's static crackle) on top of their tail sway,
/// <see cref="KuroTailSway"/>; the Mochi kinds have their wink instead). Rare on purpose, 20 to 60 seconds apart, and only while the mascot is relaxed. Pure so the rules can be tested.
/// </summary>
public static class MascotHabits
{
    public const double MinSeconds = 20;
    public const double MaxSeconds = 60;

    private static readonly MascotHabit[] Mochi = { MascotHabit.SoftBreathe, MascotHabit.HeadTilt, MascotHabit.DoubleBlink, MascotHabit.Wave };
    private static readonly MascotHabit[] EyesOnlyHabits = { MascotHabit.DoubleBlink, MascotHabit.HeadTilt };
    private static readonly MascotHabit[] Pengu = { MascotHabit.FlipperFlap, MascotHabit.HeadTilt, MascotHabit.Hop };
    private static readonly MascotHabit[] Usagi = { MascotHabit.EarFlop, MascotHabit.NoseTwitch, MascotHabit.HeadTilt };
    private static readonly MascotHabit[] Shiba = { MascotHabit.EarFlick, MascotHabit.HeadTilt };
    private static readonly MascotHabit[] Kuma = { MascotHabit.EarTwitch, MascotHabit.HeadTilt };
    private static readonly MascotHabit[] Kuro = { MascotHabit.EarFlick, MascotHabit.StaticCrackle };
    private static readonly MascotHabit[] Shiro = { MascotHabit.EarFlick };

    /// <summary>The wait until the next habit; <paramref name="unit"/> is a random number from 0 to 1.</summary>
    public static TimeSpan NextDelay(double unit) =>
        TimeSpan.FromSeconds(MinSeconds + Clamp(unit) * (MaxSeconds - MinSeconds));

    /// <summary>The habits a mascot has.</summary>
    public static MascotHabit[] For(MascotKind kind) => kind switch
    {
        MascotKind.Mochi or MascotKind.MatchaMochi or MascotKind.HojichaMochi => Mochi,
        MascotKind.PenguinMochi => Pengu,
        MascotKind.Usagi => Usagi,
        MascotKind.Shiba => Shiba,
        MascotKind.Kuma => Kuma,
        MascotKind.Kuro => Kuro,
        MascotKind.Shiro => Shiro,
        MascotKind.EyesOnly => EyesOnlyHabits,
        _ => Array.Empty<MascotHabit>(),
    };

    /// <summary>One of the mascot's habits, picked evenly by <paramref name="unit"/> (0 to 1); <see cref="MascotHabit.None"/> if it has none.</summary>
    public static MascotHabit Pick(MascotKind kind, double unit)
    {
        var habits = For(kind);
        if (habits.Length == 0) return MascotHabit.None;
        int index = (int)Math.Floor(Clamp(unit) * habits.Length);
        return habits[Math.Min(index, habits.Length - 1)];
    }

    /// <summary>
    /// Only while relaxed and still: idle, thinking, happy, coffee, eating, proud or birthday. Not while asleep, unwell, busy or sad, and not
    /// with the faces that already move the whole body (Music, Cheering, Excited, Victory), so a habit never fights a dance.
    /// </summary>
    public static bool CanAct(MascotMood mood) =>
        mood is MascotMood.Idle or MascotMood.Waiting or MascotMood.Happy or MascotMood.Coffee
            or MascotMood.Eating or MascotMood.Proud or MascotMood.Birthday;

    private static double Clamp(double unit) => double.IsFinite(unit) ? Math.Clamp(unit, 0, 1) : 0.5;
}
