using System;

namespace MochiDock.Core;

/// <summary>
/// Pure rules for Mochi's occasional autonomous look-around when the pointer has been still for a while.
/// One-shot glances only: never keeps a per-frame render loop running at idle.
/// </summary>
public static class MascotIdleGaze
{
    /// <summary>The pointer must be still for at least this long before Mochi looks around on his own.</summary>
    public static readonly TimeSpan LookAroundAfter = TimeSpan.FromSeconds(8);

    public const double MinSeconds = 8;
    public const double MaxSeconds = 18;

    private static readonly (double X, double Y)[] Targets =
    {
        (-1.6, -0.4),
        (1.6, -0.4),
        (-1.3, -1.2),
        (1.3, -1.2),
        (0.0, -1.5),
    };

    /// <summary>Wait until the next look-around check; <paramref name="unit"/> is a random number from 0 to 1.</summary>
    public static TimeSpan NextDelay(double unit) =>
        TimeSpan.FromSeconds(MinSeconds + Clamp(unit) * (MaxSeconds - MinSeconds));

    /// <summary>Only while plainly idling: Waiting already glances up-right, and active/still/sleeping faces own their own gaze.</summary>
    public static bool CanLookAround(MascotMood mood) => mood == MascotMood.Idle;

    /// <summary>Picks one gentle eye offset within the 2.2-unit gaze radius.</summary>
    public static (double X, double Y) PickOffset(double unit)
    {
        int index = (int)Math.Floor(Clamp(unit) * Targets.Length);
        return Targets[Math.Min(index, Targets.Length - 1)];
    }

    private static double Clamp(double unit) => double.IsFinite(unit) ? Math.Clamp(unit, 0, 1) : 0.5;
}
