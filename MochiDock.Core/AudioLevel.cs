namespace MochiDock.Core;

/// <summary>The length of an app's level bar in the App volume list, 0 to 1, from the peaks Windows reports.</summary>
public static class AudioLevel
{
    /// <summary>The quietest sound that still shows; loudness is heard in decibels, so the bar is drawn in them.</summary>
    public const double FloorDb = -50;
    /// <summary>How much the bar falls between two looks. It rises at once.</summary>
    public const double Fall = 0.06;
    private const double Smallest = 0.04;

    public static double FromPeak(float peak)
    {
        if (!float.IsFinite(peak) || peak <= 0) return 0;
        double db = 20 * Math.Log10(Math.Min(peak, 1f));
        return db < FloorDb ? 0 : Math.Max(Smallest, 1 - db / FloorDb);
    }

    public static double Next(double now, float peak) => Math.Max(FromPeak(peak), Math.Max(0, now - Fall));

    /// <summary>What the bar shows when Windows animations are off: full while the app plays, nothing while it is silent.</summary>
    public static double Still(double level) => level > 0 ? 1 : 0;
}
