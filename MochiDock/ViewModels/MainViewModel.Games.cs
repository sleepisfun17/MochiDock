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
        var mine = SessionsFor(names, 5).Where(s => s.AverageFps > 0).ToList();
        return mine.Count == 0 ? null : mine.Average(s => s.AverageFps);
    }

    /// <summary>The newest recorded sessions of a game (matched by any of its names, ignoring case and .exe), newest first, with their trend text filled in.</summary>
    public IReadOnlyList<GameSessionRecord> SessionsFor(IEnumerable<string> names, int max = GameSessionFormat.PerGameCap)
    {
        var keys = names.Select(GameProfiles.Key).Where(k => k.Length > 0).ToHashSet();
        var all = _gameSessions.Sessions;
        var result = new List<GameSessionRecord>();
        for (int i = 0; i < all.Count && result.Count < max; i++)
        {
            if (!keys.Contains(GameProfiles.Key(all[i].Game))) continue;
            var trend = GameTrend.Compare(all[i], all.Skip(i + 1));
            all[i].TrendText = trend == null ? "" : GameTrend.Line(trend);
            result.Add(all[i]);
        }
        return result;
    }

    /// <summary>Every name playtime has been recorded under, for matching a shortcut by hand.</summary>
    public IReadOnlyList<string> RecordedGameNames() => _playtime.Ledger.Lifetime.Keys.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
}
