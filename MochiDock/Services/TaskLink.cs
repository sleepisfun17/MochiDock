using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using MochiDock.Core;
using MochiDock.Models;

namespace MochiDock.Services;

/// <summary>
/// Tasks as the texts that linked PCs compare (<see cref="LinkRecords"/>). The parts of a task are linked separately, so a note changed on
/// one PC and a tick on another are both kept. Due times are written as the clock shows them, so an all-day task keeps its day in another
/// time zone; the moments a task was made and finished are written in UTC.
/// </summary>
public static class TaskLink
{
    private const string Note = "note", Steps = "steps", Done = "done", Focus = "focus";
    private const string Wall = "yyyy-MM-ddTHH:mm:ss.FFFFFFF";

    public static Dictionary<string, string> Flatten(IEnumerable<TodoTaskItem> tasks)
    {
        var flat = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var task in tasks)
        {
            if (string.IsNullOrWhiteSpace(task.Id) || !flat.TryAdd(LinkRecords.TaskKey(task.Id, LinkRecords.What), WhatOf(task))) continue;
            void Add(string part, JsonNode? value) { if (value != null) flat[LinkRecords.TaskKey(task.Id, part)] = value.ToJsonString(); }
            Add(Note, string.IsNullOrEmpty(task.Note) ? null : JsonValue.Create(task.Note));
            Add(Steps, task.Steps is { Count: > 0 } steps ? JsonSerializer.SerializeToNode(steps) : null);
            Add(Focus, task.FocusMinutes > 0 ? JsonValue.Create(task.FocusMinutes) : null);
            if (task.IsCompleted) Add(Done, new JsonObject { ["At"] = task.CompletedAt is { } at ? Moment(at) : null, ["Next"] = task.NextId });
        }
        return flat;
    }

    private static string WhatOf(TodoTaskItem task)
    {
        var what = new JsonObject { ["Title"] = task.Title ?? "", ["Created"] = Moment(task.CreatedAt) };
        if (task.DueTime is { } due) what["Due"] = Clock(due);
        if (task.AllDay) what["AllDay"] = true;
        if (task.Repeat is { } repeat) what["Repeat"] = new JsonObject { ["Rule"] = repeat.Rule, ["Scheduled"] = Clock(repeat.Scheduled), ["AllDay"] = repeat.AllDay };
        return what.ToJsonString();
    }

    private static string Clock(DateTime time) => time.ToString(Wall, CultureInfo.InvariantCulture);
    private static string Moment(DateTime time) => time.ToUniversalTime().ToString(Wall, CultureInfo.InvariantCulture) + "Z";
    private static DateTime ReadClock(JsonNode? node) => DateTime.ParseExact(node!.GetValue<string>(), Wall, CultureInfo.InvariantCulture);
    private static DateTime ReadMoment(JsonNode? node) =>
        DateTime.ParseExact(node!.GetValue<string>(), Wall + "Z", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal).ToLocalTime();

    /// <summary>Whether a part from another PC can be read. One that only a newer version knows is kept and passed on.</summary>
    public static bool Usable(string key, string value)
    {
        if (LinkRecords.Task(key) is not { } task) return false;
        try { Set(new TodoTaskItem(), task.Part, value); return true; }
        // NullReferenceException: a value that is not there.
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException or NotSupportedException or NullReferenceException) { return false; }
    }

    /// <summary>Puts one part into a task; null empties it.</summary>
    public static void Set(TodoTaskItem task, string part, string? value)
    {
        var node = value == null ? null : JsonNode.Parse(value);
        switch (part)
        {
            case LinkRecords.What:
                string title = node!["Title"]!.GetValue<string>();
                DateTime created = ReadMoment(node["Created"]);
                DateTime? due = node["Due"] is { } d ? ReadClock(d) : null;
                bool allDay = node["AllDay"]?.GetValue<bool>() ?? false;
                var repeat = node["Repeat"] is { } r ? new TaskRepeat(r["Rule"]!.GetValue<string>(), ReadClock(r["Scheduled"]), r["AllDay"]!.GetValue<bool>()) : null;
                (task.Title, task.CreatedAt, task.DueTime, task.AllDay, task.Repeat) = (title, created, due, allDay, repeat);
                break;
            case Note: task.Note = TaskNote.Clean(node?.GetValue<string>()); break;
            case Steps: task.Steps = node.Deserialize<List<TaskStep>>(); break;
            case Focus: task.FocusMinutes = Math.Max(0, node?.GetValue<int>() ?? 0); break;
            case Done:
                DateTime? at = node?["At"] is { } a ? ReadMoment(a) : null;
                (task.CompletedAt, task.NextId) = (at, node?["Next"]?.GetValue<string>());
                task.IsCompleted = node != null;
                break;
        }
    }
}
