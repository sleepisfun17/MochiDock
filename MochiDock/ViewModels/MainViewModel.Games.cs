using System;
using System.Collections.Generic;
using System.Linq;
using MochiDock.Core;

namespace MochiDock.ViewModels;

// The Games tab: its stats come from the same playtime ledger and session records as the Games page.
public partial class MainViewModel
{
    public GameStats StatsFor(IEnumerable<string> names) =>
        GameShortcuts.Stats(_playtime.Ledger, names, DateTime.Now, _settings.WeekStartsOnMonday);

    /// <summary>Average FPS over the recorded sessions of these names, or null when there are none.</summary>
    public double? AverageFpsFor(IEnumerable<string> names)
    {
        var keys = names.Select(GameProfiles.Key).ToHashSet();
        var mine = RecentGameSessions.Where(s => keys.Contains(GameProfiles.Key(s.Game)) && s.AverageFps > 0).ToList();
        return mine.Count == 0 ? null : mine.Average(s => s.AverageFps);
    }

    /// <summary>Every name playtime has been recorded under, for matching a shortcut by hand.</summary>
    public IReadOnlyList<string> RecordedGameNames() => _playtime.Ledger.Lifetime.Keys.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
}
