namespace MochiDock.Core;

/// <summary>Why notifications are being held (counted for a summary) instead of shown. Games have their own hold and summary.</summary>
public enum HoldReason { None, Meeting, Focus, FullScreen, QuietHours, Snooze }

/// <summary>Which situations hold notifications automatically (Settings, Notifications, Automatic quiet). All off by default.</summary>
public readonly record struct AutoQuietOptions(bool DuringMeetings, bool DuringFocus, bool DuringFullScreen);

/// <summary>
/// Automatic quiet: holds notifications during a calendar meeting, a Pomodoro work session or a full-screen or presenting app,
/// and words the summary shown when it ends. Quiet hours and snooze are reported as reasons too, so what arrived during them
/// can be summarised instead of being dropped.
/// </summary>
public static class AutoQuietPolicy
{
    /// <summary>
    /// The automatic hold in effect, or <see cref="HoldReason.None"/>. A running game never adds a full-screen hold: games have
    /// their own Do not disturb switch, and turning that off must keep game-time notifications visible.
    /// </summary>
    public static HoldReason Decide(AutoQuietOptions options, CalendarActivityKind calendarActivity, bool focusSessionWorking, bool fullScreenOrPresenting, bool gameRunning)
    {
        if (options.DuringMeetings && calendarActivity == CalendarActivityKind.Meeting) return HoldReason.Meeting;
        if (options.DuringFocus && focusSessionWorking) return HoldReason.Focus;
        if (options.DuringFullScreen && fullScreenOrPresenting && !gameRunning) return HoldReason.FullScreen;
        return HoldReason.None;
    }

    /// <summary>Snooze or quiet hours in effect at <paramref name="now"/> (the app mutes are not a reason: muted apps are not summarised).</summary>
    public static HoldReason QuietReason(DateTime now, DateTime snoozedUntil, bool quietHoursEnabled, string? quietStart, string? quietEnd)
    {
        if (now < snoozedUntil) return HoldReason.Snooze;
        if (quietHoursEnabled && SettingsValidation.IsQuietTime(now.TimeOfDay, quietStart, quietEnd)) return HoldReason.QuietHours;
        return HoldReason.None;
    }

    /// <summary>Title and subtitle of the summary card shown when a hold ends.</summary>
    public static (string Title, string Subtitle) SummaryHeading(HoldReason reason) => reason switch
    {
        HoldReason.Meeting => ("📅 Meeting over", "While you were in the meeting:"),
        HoldReason.Focus => ("🍅 Focus session done", "While you were focusing:"),
        HoldReason.FullScreen => ("🖥️ Welcome back", "While a full-screen app was open:"),
        HoldReason.QuietHours => ("🌙 Quiet hours are over", "While notifications were quiet:"),
        HoldReason.Snooze => ("🔔 Snooze is over", "While notifications were snoozed:"),
        _ => ("👋 Welcome back", "While you were away:"),
    };
}

/// <summary>
/// Notifications that arrived while held, counted per app for one "while you were away" summary. Not thread-safe: use it on
/// the UI thread, where notifications are handled.
/// </summary>
public sealed class MissedNotifications
{
    public const int MaxPreviews = 20;
    static readonly string[] Order = ["WhatsApp", "Discord", "Apps", "Email"];

    readonly Dictionary<string, int> _counts = new(StringComparer.Ordinal);
    readonly List<string> _previews = new();

    /// <summary>The reason of the most recent notification held; it titles the summary.</summary>
    public HoldReason Reason { get; private set; }

    public int Total => _counts.Values.Sum();
    public bool IsEmpty => _counts.Count == 0;
    public IReadOnlyList<string> Previews => _previews;
    public int Count(string app) => _counts.TryGetValue(app, out int n) ? n : 0;

    /// <summary>Counts one notification of <paramref name="app"/> ("WhatsApp", "Discord", "Apps" or "Email").</summary>
    public void Add(string app, string preview, HoldReason reason)
    {
        if (reason == HoldReason.None) throw new ArgumentException("A held notification needs a reason.", nameof(reason));
        _counts[app] = Count(app) + 1;
        Reason = reason;
        if (!string.IsNullOrWhiteSpace(preview))
        {
            _previews.Add(preview);
            if (_previews.Count > MaxPreviews) _previews.RemoveAt(0);
        }
    }

    /// <summary>One phrase per app, in a fixed order, worded like the gaming summary ("2 WhatsApp messages · 1 email").</summary>
    public IReadOnlyList<string> Details()
    {
        var details = new List<string>();
        foreach (string app in Order.Concat(_counts.Keys.Except(Order).Order(StringComparer.Ordinal)))
        {
            int n = Count(app);
            if (n == 0) continue;
            details.Add(app switch
            {
                "WhatsApp" => $"{n} WhatsApp message{(n > 1 ? "s" : "")}",
                "Discord" => $"{n} Discord message{(n > 1 ? "s" : "")}",
                "Apps" => $"{n} app notification{(n > 1 ? "s" : "")}",
                "Email" => $"{n} email{(n > 1 ? "s" : "")}",
                _ => $"{n} {app} notification{(n > 1 ? "s" : "")}",
            });
        }
        return details;
    }

    public void Clear()
    {
        _counts.Clear();
        _previews.Clear();
        Reason = HoldReason.None;
    }
}
