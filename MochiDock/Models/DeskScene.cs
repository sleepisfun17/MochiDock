using MochiDock.Core;

namespace MochiDock.Models;

/// <summary>
/// A named set of desktop changes applied together. Every action is optional: null (or an empty launch list) leaves that part of the
/// desktop as it is.
/// </summary>
public sealed class DeskScene
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>An emoji or a character shown before the name; may be empty.</summary>
    public string Icon { get; set; } = "";
    /// <summary>A global shortcut such as "Ctrl+Alt+F1", or null for none.</summary>
    public string? Hotkey { get; set; }
    /// <summary>Whether the scene is offered in the dock, the command box and by its shortcut. The starter scenes begin turned off.</summary>
    public bool Enabled { get; set; }

    public string? AudioOutputDeviceId { get; set; }
    public int? MasterVolumePercent { get; set; }
    /// <summary>The name of a preset in <see cref="AppSettings.BrightnessPresets"/>.</summary>
    public string? MonitorBrightnessPreset { get; set; }
    public bool? QuietMode { get; set; }
    public string? ThemeId { get; set; }
    public string? MascotId { get; set; }
    public int? StartFocusMinutes { get; set; }
    /// <summary>Links and programs to open, one <see cref="LaunchTarget"/> line each.</summary>
    public List<string> LaunchTargets { get; set; } = [];

    public bool DoesNothing() =>
        AudioOutputDeviceId is null && MasterVolumePercent is null && MonitorBrightnessPreset is null && QuietMode is null
        && ThemeId is null && MascotId is null && StartFocusMinutes is null && LaunchTargets.Count == 0;

    /// <summary>A copy that shares nothing with this scene.</summary>
    public DeskScene Copy()
    {
        var copy = (DeskScene)MemberwiseClone();
        copy.LaunchTargets = [.. LaunchTargets];
        return copy;
    }
}

/// <summary>The rules for the saved list of scenes: starter scenes, cleaning, and the edits Settings offers.</summary>
public static class DeskScenes
{
    public const int MaxCount = 12, MaxNameLength = 20, MaxLaunchTargets = 8;

    /// <summary>The starter scenes, all turned off. They name no device or program, because those differ on every PC.</summary>
    public static List<DeskScene> Defaults() =>
    [
        new() { Id = "coding", Name = "Coding", Icon = "💻", QuietMode = false, MonitorBrightnessPreset = "Day" },
        new() { Id = "gaming", Name = "Gaming", Icon = "🎮", MasterVolumePercent = 60, MonitorBrightnessPreset = "Day" },
        new() { Id = "study", Name = "Study", Icon = "📚", MasterVolumePercent = 20, QuietMode = true, StartFocusMinutes = 25 },
        new() { Id = "standby", Name = "StandBy", Icon = "🌙", MasterVolumePercent = 15, MonitorBrightnessPreset = "Night", QuietMode = true },
    ];

    /// <summary>
    /// Cleans a stored list. A file from before scenes existed (null) gets the starter scenes; an empty list stays empty, because the user
    /// deleted them. Every scene gets a name and an id of its own, and numbers are kept in range.
    /// </summary>
    public static List<DeskScene> Normalize(IEnumerable<DeskScene?>? stored)
    {
        if (stored is null) return Defaults();
        var result = new List<DeskScene>();
        foreach (var scene in stored)
        {
            if (scene is null) continue;
            string id = (scene.Id ?? "").Trim();
            scene.Id = id.Length == 0 || result.Any(s => s.Id == id) ? NewId() : id;
            scene.Name = UniqueName(result, scene.Name);
            scene.Icon = CleanIcon(scene.Icon);
            scene.Hotkey = Blank(scene.Hotkey);
            scene.AudioOutputDeviceId = Blank(scene.AudioOutputDeviceId);
            scene.MonitorBrightnessPreset = Blank(scene.MonitorBrightnessPreset);
            scene.ThemeId = Blank(scene.ThemeId) is { } theme ? ThemePolicy.Normalize(theme) : null;
            scene.MascotId = Blank(scene.MascotId) is { } mascot ? MascotChoice.Normalize(mascot) : null;
            if (scene.MasterVolumePercent is { } volume) scene.MasterVolumePercent = Math.Clamp(volume, 0, 100);
            if (scene.StartFocusMinutes is { } minutes) scene.StartFocusMinutes = minutes < 1 ? null : Math.Min(minutes, FocusLengths.MaxFocus);
            scene.LaunchTargets = CleanTargets(scene.LaunchTargets);
            result.Add(scene);
            if (result.Count == MaxCount) break;
        }
        return result;
    }

    public static DeskScene? Find(IEnumerable<DeskScene> scenes, string? id) => scenes.FirstOrDefault(s => s.Id == id);

    /// <summary>Adds an empty scene, turned on. Null when the list is full.</summary>
    public static DeskScene? Add(List<DeskScene> scenes)
    {
        if (scenes.Count >= MaxCount) return null;
        var scene = new DeskScene { Id = NewId(), Name = UniqueName(scenes, "New scene"), Icon = "✨", Enabled = true };
        scenes.Add(scene);
        return scene;
    }

    /// <summary>Puts a copy right after the scene, without its shortcut, which only one scene can have. Null when there is no room.</summary>
    public static DeskScene? Duplicate(List<DeskScene> scenes, string id)
    {
        int index = scenes.FindIndex(s => s.Id == id);
        if (index < 0 || scenes.Count >= MaxCount) return null;
        var copy = scenes[index].Copy();
        copy.Id = NewId();
        copy.Hotkey = null;
        copy.Name = UniqueName(scenes, copy.Name);
        scenes.Insert(index + 1, copy);
        return copy;
    }

    /// <summary>Moves a scene to <paramref name="index"/>, kept inside the list.</summary>
    public static void Move(List<DeskScene> scenes, string id, int index)
    {
        if (Find(scenes, id) is not { } scene) return;
        scenes.Remove(scene);
        scenes.Insert(Math.Clamp(index, 0, scenes.Count), scene);
    }

    /// <summary>The trimmed name, with a number behind it when another scene already has it: the command box finds scenes by name.</summary>
    public static string UniqueName(IReadOnlyCollection<DeskScene> others, string? name)
    {
        string wanted = (name ?? "").Trim();
        if (wanted.Length == 0) wanted = "Scene";
        wanted = Cut(wanted, MaxNameLength);
        string unique = wanted;
        for (int n = 2; others.Any(s => string.Equals(s.Name, unique, StringComparison.OrdinalIgnoreCase)); n++)
        {
            string number = " " + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
            unique = Cut(wanted, MaxNameLength - number.Length) + number;
        }
        return unique;
    }

    /// <summary>The first visible character, whole: an emoji can be several code units long.</summary>
    public static string CleanIcon(string? icon)
    {
        string text = (icon ?? "").Trim();
        if (text.Length == 0) return "";
        string first = System.Globalization.StringInfo.GetNextTextElement(text);
        return first.Length > 16 || first.Any(char.IsControl) ? "" : first;
    }

    public static List<string> CleanTargets(IEnumerable<string?>? lines) =>
        (lines ?? []).Select(l => (l ?? "").Trim()).Where(l => l.Length is > 0 and <= LaunchTarget.MaxLength).Take(MaxLaunchTargets).ToList();

    private static string NewId() => Guid.NewGuid().ToString("N");
    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    // Never ends in half an emoji.
    private static string Cut(string text, int length)
    {
        if (text.Length <= length) return text;
        if (char.IsHighSurrogate(text[length - 1])) length--;
        return text[..length].TrimEnd();
    }
}
