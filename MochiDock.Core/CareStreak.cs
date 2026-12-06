using System;
using System.Collections.Generic;
using System.Linq;

namespace MochiDock.Core;

/// <summary>The care streak and the best one so far, in days.</summary>
public readonly record struct CareStreakResult(int Current, int Best);

/// <summary>
/// The Room's daily care streak: a day counts when the mascot was petted or a habit was ticked (<see cref="DayActivity.Cared"/>).
/// It is forgiving: one missed day only pauses the streak (that day does not count, the streak goes on); two missed days in a row
/// end it. Today not cared for yet is a pause, not a miss that ends anything. Pure so the rule can be tested.
/// </summary>
public static class CareStreak
{
    public static CareStreakResult Compute(IEnumerable<DateTime> caredDays, DateTime today)
    {
        var cared = new HashSet<DateTime>(caredDays.Select(d => d.Date));
        today = today.Date;

        int current = 0, missed = 0;
        var startDay = cared.Contains(today) ? today : today.AddDays(-1);
        for (var day = startDay; missed < 2 && cared.Count > 0; day = day.AddDays(-1))
        {
            if (cared.Contains(day)) { current++; missed = 0; }
            else missed++;
            if (day < cared.Min()) break;
        }

        int best = 0, run = 0, gap = 0;
        if (cared.Count > 0)
        {
            for (var day = cared.Min(); day <= today; day = day.AddDays(1))
            {
                if (cared.Contains(day)) { run++; gap = 0; }
                else if (++gap >= 2) run = 0;
                best = Math.Max(best, run);
            }
        }
        return new CareStreakResult(current, Math.Max(best, current));
    }
}

/// <summary>One accessory the mascot can wear in the Room, and the care streak that unlocks it.</summary>
public sealed record Accessory(string Id, string Name, int StreakDays);

/// <summary>
/// The Room's accessories. Each unlocks when the care streak reaches its days and stays unlocked for good (the ledger keeps it,
/// <see cref="ActivityLedger.UnlockedAccessories"/>), so a broken streak never takes one away.
/// </summary>
public static class AccessoryCatalog
{
    public const string Bow = "bow";
    public const string Flower = "flower";
    public const string Beanie = "beanie";
    public const string Crown = "crown";

    public static readonly IReadOnlyList<Accessory> All = new[]
    {
        new Accessory(Bow, "Bow", 3),
        new Accessory(Flower, "Flower clip", 7),
        new Accessory(Beanie, "Beanie", 14),
        new Accessory(Crown, "Tiny crown", 30),
    };

    public static Accessory? Find(string? id) =>
        All.FirstOrDefault(a => string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>The accessories a streak of <paramref name="streakDays"/> earns.</summary>
    public static IEnumerable<Accessory> EarnedBy(int streakDays) => All.Where(a => streakDays >= a.StreakDays);

    /// <summary>The accessory to draw: the chosen one if it is unlocked, otherwise none.</summary>
    public static string? Worn(string? chosen, IEnumerable<string> unlocked) =>
        Find(chosen) is { } item && unlocked.Contains(item.Id, StringComparer.OrdinalIgnoreCase) ? item.Id : null;
}
