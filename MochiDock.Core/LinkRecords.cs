namespace MochiDock.Core;

/// <summary>
/// What is linked besides settings: tasks ("Tasks/id/part"), habit ticks ("HabitTicks/yyyy-MM-dd/id"), the fasting records and
/// prayer log (<see cref="WorshipLink"/>), and the day log (<see cref="Core.DayLog"/>). They have a file and a
/// <see cref="LinkState"/> of their own and follow the same rules; what is special about them is here. A task exists as long as its part
/// <see cref="What"/> has a value. Its other parts are only there when they are not empty.
/// </summary>
public static class LinkRecords
{
    public const string Tasks = "tasks", Ticks = "ticks", Fasting = "fasting", Prayers = "prayers", DayLog = "daylog";
    /// <summary>The part with the title, date and repeat.</summary>
    public const string What = "what";
    const string TaskPrefix = "Tasks/", TickPrefix = "HabitTicks/";

    /// <summary>The group of each kind of key.</summary>
    internal static readonly Dictionary<string, string> Kinds = new(StringComparer.Ordinal) { ["Tasks"] = Tasks, ["HabitTicks"] = Ticks, ["Fasting"] = Fasting, ["PrayerLog"] = Prayers, ["DayLog"] = DayLog };

    /// <summary>Ticks of older days are not linked. A little less than the days the ledger keeps, so a day it drops never looks unticked.</summary>
    public const int TickDays = ActivityLedger.KeepDays - 2;
    /// <summary>How long a deletion is remembered, for a PC that was off.</summary>
    static readonly long Forget = (long)TimeSpan.FromDays(366).TotalMilliseconds;

    public static bool IsRecord(string group) => Kinds.ContainsValue(group);

    public static string TaskKey(string id, string part) => TaskPrefix + id + "/" + part;

    public static (string Id, string Part)? Task(string key) =>
        key.StartsWith(TaskPrefix, StringComparison.Ordinal) && key.LastIndexOf('/') is var end && end > TaskPrefix.Length
            ? (key[TaskPrefix.Length..end], key[(end + 1)..]) : null;

    public static string TickKey(string day, string habit) => TickPrefix + day + "/" + habit;

    public static (DateTime Day, string Habit)? Tick(string key) =>
        key.StartsWith(TickPrefix, StringComparison.Ordinal) && key.Length > TickPrefix.Length + 11 && key[TickPrefix.Length + 10] == '/'
        && ActivityLedger.ParseKey(key.Substring(TickPrefix.Length, 10)) is { } day ? (day, key[(TickPrefix.Length + 11)..]) : null;

    /// <summary>The ticks of the ledger that are linked.</summary>
    public static Dictionary<string, string> FlattenTicks(ActivityLedger ledger, DateTime today)
    {
        var flat = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (day, activity) in ledger.Days)
            foreach (var habit in activity?.HabitsDone ?? [])
                if (Tick(TickKey(day, habit)) is { } tick && IsRecent(tick.Day, today)) flat[TickKey(day, habit)] = "true";
        return flat;
    }

    static bool IsRecent(DateTime day, DateTime today) => day > today.Date.AddDays(-TickDays);

    static bool IsKept(string key, string? value, long changed, DateTimeOffset now) =>
        Tick(key) is { } tick ? IsRecent(tick.Day, now.LocalDateTime) : value != null || changed > now.ToUnixTimeMilliseconds() - Forget;

    /// <summary>
    /// The files of the other PCs without what is too old and without the parts of tasks that are deleted; also takes the old out of
    /// <paramref name="state"/>. Call before <see cref="LinkState.Observe"/>, and <see cref="DropDeletedParts"/> after the merge.
    /// </summary>
    public static List<LinkFile> Prepare(LinkState state, IReadOnlyList<LinkFile> files, DateTimeOffset now)
    {
        state.Drop(state.Values.Where(v => !IsKept(v.Key, v.Value.Value, v.Value.Changed, now)).Select(v => v.Key));
        var newest = new Dictionary<string, (string? Value, long Changed)>(StringComparer.Ordinal);
        foreach (var (key, value) in state.Values.Select(v => (v.Key, (v.Value.Value, v.Value.Changed))).Concat(files.SelectMany(f => f.Values.Select(v => (v.Key, v.Value)))))
            if (Task(key) is { Part: What } task && (!newest.TryGetValue(task.Id, out var known) || value.Changed > known.Changed ||
                value.Changed == known.Changed && string.CompareOrdinal(value.Value, known.Value) > 0)) newest[task.Id] = value;
        return files.Select(f => f with
        {
            Values = f.Values.Where(v => IsKept(v.Key, v.Value.Value, v.Value.Changed, now) &&
                (Task(v.Key) is not { } task || task.Part == What || newest.TryGetValue(task.Id, out var what) && what.Value != null))
                .ToDictionary(v => v.Key, v => v.Value, StringComparer.Ordinal),
        }).ToList();
    }

    /// <summary>A deleted task is remembered by one mark; its note, checklist and the rest are forgotten.</summary>
    public static void DropDeletedParts(LinkState state) => state.Drop(state.Values.Keys.Where(key =>
        Task(key) is { } task && task.Part != What && state.Values.GetValueOrDefault(TaskKey(task.Id, What))?.Value == null));

    /// <summary>The id of the task that follows a repeating one. The same on every PC, so ticking it on two of them makes one next task.</summary>
    public static string NextTaskId(string id) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes("MochiDock next " + id)), 0, 16).ToLowerInvariant();

    /// <summary>
    /// Habits with the same name as one: every PC keeps the one with the lowest id. <paramref name="before"/> is the list before another
    /// PC's changes came; a habit that is gone while one with its name is there was joined by that PC.
    /// </summary>
    /// <returns>The list, and for each habit that is no longer in it the one that takes its ticks.</returns>
    public static (List<HabitDefinition> Habits, Dictionary<string, string> Moved) JoinHabits(IReadOnlyList<HabitDefinition> before, IReadOnlyList<HabitDefinition> now)
    {
        static string Name(HabitDefinition h) => (h.Name ?? "").Trim().ToUpperInvariant();
        var keep = now.Where(h => Name(h).Length > 0).GroupBy(Name).ToDictionary(g => g.Key, g => g.Select(h => h.Id).Min(StringComparer.Ordinal)!, StringComparer.Ordinal);
        var ids = now.Select(h => h.Id).ToHashSet(StringComparer.Ordinal);
        var moved = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var habit in now.Concat(before.Where(h => !ids.Contains(h.Id))))
            if (keep.TryGetValue(Name(habit), out var id) && id != habit.Id) moved[habit.Id] = id;
        return (now.Where(h => !moved.ContainsKey(h.Id)).ToList(), moved);
    }
}
