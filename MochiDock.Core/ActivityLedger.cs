using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace MochiDock.Core;

/// <summary>The message sources the ledger counts (the keys of <see cref="DayActivity.Messages"/>).</summary>
public static class ActivitySource
{
    public const string WhatsApp = "WhatsApp";
    public const string Email = "Email";
    public const string Discord = "Discord";
    public const string Apps = "Apps";
    public static readonly string[] All = { WhatsApp, Email, Discord, Apps };
}

/// <summary>What happened on one local day. Plain properties and dictionaries so the ledger serialises as readable JSON.</summary>
public sealed class DayActivity
{
    /// <summary>Minutes of finished focus sessions (work phases only).</summary>
    public int FocusMinutes { get; set; }
    public int FocusSessions { get; set; }
    public int TasksDone { get; set; }
    /// <summary>Messages that arrived, per <see cref="ActivitySource"/>.</summary>
    public Dictionary<string, int> Messages { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Times the mascot was petted.</summary>
    public int Pets { get; set; }
    /// <summary>Minutes the mascot wore each face, by <see cref="MascotMood"/> name.</summary>
    public Dictionary<string, int> MoodMinutes { get; set; } = new(StringComparer.Ordinal);
    /// <summary>Ids of the habits ticked off that day.</summary>
    public List<string> HabitsDone { get; set; } = new();
    /// <summary>The mascot was cared for: petted, or a habit was ticked. Days like this make the care streak (<see cref="CareStreak"/>).</summary>
    public bool Cared { get; set; }

    public int MessageCount(string source) => Messages.TryGetValue(source, out var n) ? n : 0;
    public int MessagesTotal => Messages.Values.Sum();

    /// <summary>The face worn the longest that day, or null when none was logged.</summary>
    public MascotMood? TopMood
    {
        get
        {
            var best = MoodMinutes.Where(m => m.Value > 0 && Enum.TryParse<MascotMood>(m.Key, out _))
                .OrderByDescending(m => m.Value).ThenBy(m => m.Key, StringComparer.Ordinal).FirstOrDefault();
            return best.Key is { } key ? Enum.Parse<MascotMood>(key) : null;
        }
    }
}

/// <summary>
/// A daily activity log for the Week in review, Countdowns and habits and Room tabs, kept on this PC for <see cref="KeepDays"/> days
/// (MochiDock.Services.ActivityStore saves it as %LocalAppData%\MochiDock\Activity.json). It also keeps what the Room has earned for
/// good, so a broken streak never takes an accessory away, and which week's review notice was shown.
/// </summary>
public sealed class ActivityLedger
{
    public const int KeepDays = 120;

    /// <summary>"yyyy-MM-dd" (local day) -> what happened.</summary>
    public Dictionary<string, DayActivity> Days { get; set; } = new(StringComparer.Ordinal);

    /// <summary>Accessory ids unlocked so far (<see cref="AccessoryCatalog"/>); never removed.</summary>
    public List<string> UnlockedAccessories { get; set; } = new();

    /// <summary>The "yyyy-MM-dd" start of the week whose review notice was last shown.</summary>
    public string? WeekNoticeShownFor { get; set; }

    /// <summary>The "yyyy-MM-dd" local date when the week-in-review notice was last shown.</summary>
    public string? WeekNoticeShownOn { get; set; }

    /// <summary>The "yyyy-MM-dd" local date when the habit reminder was last shown.</summary>
    public string? HabitNoticeShownOn { get; set; }

    public static string Key(DateTime day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static DateTime? ParseKey(string key) =>
        DateTime.TryParseExact(key, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    /// <summary>The day's record, created when missing.</summary>
    public DayActivity Day(DateTime day)
    {
        string key = Key(day.Date);
        if (!Days.TryGetValue(key, out var record)) Days[key] = record = new DayActivity();
        record.Messages ??= new(StringComparer.OrdinalIgnoreCase);
        record.MoodMinutes ??= new(StringComparer.Ordinal);
        record.HabitsDone ??= new();
        return record;
    }

    /// <summary>The day's record, or null when nothing was logged that day (never creates one).</summary>
    public DayActivity? Find(DateTime day) => Days.TryGetValue(Key(day.Date), out var record) ? record : null;

    public void AddFocus(DateTime when, int minutes)
    {
        if (minutes <= 0) return;
        var day = Day(when);
        day.FocusMinutes += minutes;
        day.FocusSessions++;
    }

    public void AddTaskDone(DateTime when) => Day(when).TasksDone++;

    /// <summary>A task ticked off by mistake and opened again the same day.</summary>
    public void RemoveTaskDone(DateTime when)
    {
        if (Find(when) is { TasksDone: > 0 } day) day.TasksDone--;
    }

    public void AddMessage(DateTime when, string source)
    {
        if (string.IsNullOrWhiteSpace(source)) return;
        var messages = Day(when).Messages;
        messages[source] = messages.GetValueOrDefault(source) + 1;
    }

    /// <summary>A pet; it also makes the day a care day.</summary>
    public void AddPet(DateTime when)
    {
        var day = Day(when);
        day.Pets++;
        day.Cared = true;
    }

    public void AddMoodMinute(DateTime when, MascotMood mood)
    {
        var minutes = Day(when).MoodMinutes;
        string key = mood.ToString();
        minutes[key] = minutes.GetValueOrDefault(key) + 1;
    }

    /// <summary>Ticks a habit off for the day (or unticks it). Ticking makes the day a care day, unless it is added later; unticking never takes that back.</summary>
    public void SetHabitDone(DateTime when, string habitId, bool done, bool cares = true)
    {
        if (string.IsNullOrWhiteSpace(habitId)) return;
        var day = Day(when);
        bool has = day.HabitsDone.Contains(habitId, StringComparer.Ordinal);
        if (done && !has) { day.HabitsDone.Add(habitId); day.Cared |= cares; }
        else if (!done && has) day.HabitsDone.RemoveAll(h => string.Equals(h, habitId, StringComparison.Ordinal));
    }

    /// <summary>Gives the ticks of one habit to another, for two that became one.</summary>
    public void MoveHabit(string from, string to)
    {
        foreach (var day in Days.Values)
            if (day?.HabitsDone?.RemoveAll(h => h == from) > 0 && !day.HabitsDone.Contains(to)) day.HabitsDone.Add(to);
    }

    public bool IsHabitDone(DateTime day, string habitId) =>
        Find(day)?.HabitsDone?.Contains(habitId, StringComparer.Ordinal) == true;

    /// <summary>The local days that were care days.</summary>
    public IEnumerable<DateTime> CaredDays() =>
        Days.Where(d => d.Value?.Cared == true).Select(d => ParseKey(d.Key)).OfType<DateTime>();

    /// <summary>The days ticked for one habit.</summary>
    public IEnumerable<DateTime> HabitDays(string habitId) =>
        Days.Where(d => d.Value?.HabitsDone?.Contains(habitId, StringComparer.Ordinal) == true).Select(d => ParseKey(d.Key)).OfType<DateTime>();

    /// <summary>Every day from <paramref name="from"/> to <paramref name="to"/> (inclusive, local dates), with an empty record where nothing was logged.</summary>
    public IEnumerable<(DateTime Day, DayActivity Activity)> Between(DateTime from, DateTime to)
    {
        for (var day = from.Date; day <= to.Date; day = day.AddDays(1))
            yield return (day, Find(day) ?? new DayActivity());
    }

    /// <summary>Drops days older than <see cref="KeepDays"/> (and keys that are not dates).</summary>
    public void Prune(DateTime now)
    {
        var oldest = now.Date.AddDays(-(KeepDays - 1));
        foreach (var key in Days.Keys.ToList())
            if (ParseKey(key) is not { } day || day < oldest) Days.Remove(key);
    }

    /// <summary>Records an accessory as unlocked for good. True when it was new.</summary>
    public bool Unlock(string accessoryId)
    {
        if (string.IsNullOrWhiteSpace(accessoryId) || UnlockedAccessories.Contains(accessoryId, StringComparer.Ordinal)) return false;
        UnlockedAccessories.Add(accessoryId);
        return true;
    }
}
