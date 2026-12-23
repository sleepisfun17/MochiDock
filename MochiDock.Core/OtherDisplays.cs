namespace MochiDock.Core;

/// <summary>What the displays other than the main one do while the privacy screen is up. All of them are covered in black either way.</summary>
public enum OtherDisplaysMode { Black, Dim, Off }

/// <summary>What really happened to one display; a display that cannot do what was asked does the next best thing.</summary>
public enum OtherDisplayResult { Black, Dimmed, Off }

/// <summary>What a display has to get back: the brightness it had (raw, null when that was not changed) and whether it was switched off.</summary>
public sealed record DisplayChange(string Id, uint? Brightness, bool Off);

/// <summary>The monitor commands <see cref="OtherDisplays"/> needs. Every call may block for tens of milliseconds.</summary>
public interface IDisplayCommands
{
    /// <summary>Ids of the connected displays other than the main one. An id stays the same across restarts.</summary>
    IReadOnlyList<string> Others();
    /// <summary>The raw brightness, null when the display does not answer.</summary>
    uint? Brightness(string id);
    bool SetBrightness(string id, uint value);
    /// <summary>Whether the display says it is on, null when it does not answer or has no power command.</summary>
    bool? IsOn(string id);
    bool SetPower(string id, bool on);
}

/// <summary>
/// Dims or switches off the displays other than the main one and puts them back. What has to be put back is saved before a display is
/// touched, so a start after a crash can still do it. Not thread-safe: the owner runs one call at a time.
/// </summary>
public sealed class OtherDisplays(IDisplayCommands displays, Func<IReadOnlyList<DisplayChange>> load, Func<IReadOnlyList<DisplayChange>, bool> save)
{
    public static OtherDisplaysMode ParseMode(string? value) =>
        Enum.TryParse<OtherDisplaysMode>(value?.Trim(), true, out var mode) && Enum.IsDefined(mode) ? mode : OtherDisplaysMode.Black;

    public static string NormalizeMode(string? value) => ParseMode(value).ToString();

    /// <summary>One result per display. Changes nothing when what to put back cannot be saved.</summary>
    public IReadOnlyList<OtherDisplayResult> Apply(OtherDisplaysMode mode)
    {
        if (mode == OtherDisplaysMode.Black) return [];
        return displays.Others().Select(id =>
            mode == OtherDisplaysMode.Off && SwitchOff(id) ? OtherDisplayResult.Off :
            Dim(id) ? OtherDisplayResult.Dimmed : OtherDisplayResult.Black).ToList();
    }

    private bool SwitchOff(string id)
    {
        if (displays.IsOn(id) == null) return false;
        var before = Saved(id);
        if (!Save(id, new DisplayChange(id, before?.Brightness, true))) return false;
        if (displays.SetPower(id, false)) return true;
        Save(id, before);
        return false;
    }

    private bool Dim(string id)
    {
        if (displays.Brightness(id) is not { } now) return false;
        if (now == 0) return true;   // already at its lowest, by the user or by an earlier lock whose value is still saved
        var before = Saved(id);
        // A quick second lock can come before the first one's brightness is back: the higher value is the user's own.
        uint own = Math.Max(now, before?.Brightness ?? 0);
        if (!Save(id, new DisplayChange(id, own, before?.Off == true))) return false;
        if (displays.SetBrightness(id, 0)) return true;
        Save(id, before);
        return false;
    }

    /// <summary>
    /// One try at putting everything back; true when nothing is left. A display counts as done only once it says so itself, so call
    /// again after a moment. After a restart (<paramref name="afterRestart"/>) a brightness the user has changed meanwhile is left alone.
    /// </summary>
    public bool Restore(bool afterRestart = false)
    {
        var changes = load();
        if (changes.Count == 0) return true;
        var left = changes.Select(c => RestoreOne(c, afterRestart)).OfType<DisplayChange>().ToList();
        if (!left.SequenceEqual(changes)) save(left);
        return left.Count == 0;
    }

    private DisplayChange? RestoreOne(DisplayChange change, bool afterRestart)
    {
        if (change.Off)
        {
            displays.SetPower(change.Id, true);
            if (displays.IsOn(change.Id) != true) return change;
            change = change with { Off = false };
        }
        if (change.Brightness is not { } wanted) return null;
        if (displays.Brightness(change.Id) is not { } now) return change;
        if (now == wanted || (afterRestart && now != 0)) return null;
        displays.SetBrightness(change.Id, wanted);
        return change;
    }

    private DisplayChange? Saved(string id) => load().FirstOrDefault(c => c.Id == id);

    private bool Save(string id, DisplayChange? change)
    {
        var all = load().Where(c => c.Id != id).ToList();
        if (change != null) all.Add(change);
        return save(all);
    }

    /// <summary>The line under the Test button.</summary>
    public static string TestText(IReadOnlyList<OtherDisplayResult> results, bool disconnected, bool restored)
    {
        if (results.Count == 0) return "There is no other display to test.";
        var parts = new List<string>();
        void Add(OtherDisplayResult result, string text)
        {
            int count = results.Count(r => r == result);
            if (count > 0) parts.Add($"{count} {text}");
        }
        Add(OtherDisplayResult.Off, "switched off");
        Add(OtherDisplayResult.Dimmed, "dimmed");
        Add(OtherDisplayResult.Black, "can only show black");
        string line = string.Join(", ", parts) + ".";
        if (!restored) line += " One did not come back by itself. Press its power button.";
        if (disconnected) line += " Windows saw a display as unplugged, so windows may move. Black and dimmed is safer here.";
        return line;
    }
}
