using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MochiDock.Core;

/// <summary>A game the user added to the Games tab.</summary>
public sealed class GameShortcut
{
    public string Name { get; set; } = "";
    /// <summary>The .exe, .lnk or .url that starts it.</summary>
    public string Path { get; set; } = "";
    /// <summary>The name its playtime is recorded under when that differs from <see cref="Name"/>; empty matches by name and file name.</summary>
    public string RecordedAs { get; set; } = "";
    /// <summary>Optional custom icon path (.png, .jpg, .ico, .exe); empty uses the automatic icon.</summary>
    public string IconPath { get; set; } = "";
}

/// <summary>What the Games tab shows about one game.</summary>
public sealed record GameStats(double Today, double Week, double Month, double AllTime, DateTime? LastPlayed, IReadOnlyList<double> Daily);

public static class GameShortcuts
{
    public const int MaxShortcuts = 24;
    public const int ChartDays = 30;

    public static bool IsLaunchable(string? path) =>
        !string.IsNullOrWhiteSpace(path) && System.IO.Path.IsPathFullyQualified(path)
        && System.IO.Path.GetExtension(path).ToLowerInvariant() is ".exe" or ".lnk" or ".url";

    public static List<GameShortcut> Normalize(IEnumerable<GameShortcut?>? shortcuts) =>
        (shortcuts ?? Enumerable.Empty<GameShortcut?>())
        .Where(s => s is not null && IsLaunchable(s.Path))
        .Select(s => new GameShortcut
        {
            Name = string.IsNullOrWhiteSpace(s!.Name) ? System.IO.Path.GetFileNameWithoutExtension(s.Path) : s.Name.Trim(),
            Path = s.Path,
            RecordedAs = (s.RecordedAs ?? "").Trim(),
            IconPath = (s.IconPath ?? "").Trim(),
        })
        .Take(MaxShortcuts).ToList();

    /// <summary>The icon file an internet shortcut (.url) names, with environment variables expanded; null when it names none.</summary>
    public static string? UrlIconFile(IEnumerable<string> lines)
    {
        const string key = "IconFile=";
        foreach (var line in lines)
        {
            if (!line.StartsWith(key, StringComparison.OrdinalIgnoreCase)) continue;
            var file = Environment.ExpandEnvironmentVariables(line[key.Length..].Trim().Trim('"'));
            if (file.Length > 0) return file;
        }
        return null;
    }

    /// <summary>The names a shortcut's playtime may be recorded under.</summary>
    public static IReadOnlyList<string> Names(GameShortcut shortcut) =>
        string.IsNullOrWhiteSpace(shortcut.RecordedAs)
            ? new[] { shortcut.Name, System.IO.Path.GetFileNameWithoutExtension(shortcut.Path) }
            : new[] { shortcut.RecordedAs };

    public static IReadOnlyList<string> Names(RiotGame game) => game == RiotGame.Valorant
        ? new[] { "VALORANT", "VALORANT-Win64-Shipping" }
        : new[] { "League of Legends", "League of Legends (TM) Client" };

    public static GameStats Stats(GamePlaytimeLedger ledger, IEnumerable<string> names, DateTime now, bool mondayFirst)
    {
        var keys = names.Select(GameProfiles.Key).Where(k => k.Length > 0).ToHashSet();
        bool Mine(string game) => keys.Contains(GameProfiles.Key(game));

        var daily = new double[ChartDays];
        double week = 0;
        var weekStart = GamePlaytimeLedger.WeekStart(now, mondayFirst);
        for (var day = now.Date.AddDays(-(ChartDays - 1)); day <= now.Date; day = day.AddDays(1))
        {
            double seconds = ledger.Between(day, day).Where(x => Mine(x.Game)).Sum(x => x.Seconds);
            daily[(day - now.Date).Days + ChartDays - 1] = seconds;
            if (day >= weekStart) week += seconds;
        }

        var last = ledger.LastPlayed.Where(x => Mine(x.Key)).Select(x => x.Value).OrderByDescending(x => x, StringComparer.Ordinal).FirstOrDefault();
        return new GameStats(daily[^1], week, daily.Sum(), ledger.Lifetime.Where(x => Mine(x.Key)).Sum(x => x.Value),
            DateTime.TryParseExact(last, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var date) ? date : null,
            daily);
    }
}
