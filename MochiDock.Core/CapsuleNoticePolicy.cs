namespace MochiDock.Core;

/// <summary>
/// What the capsule's notice slot is showing. One value replaces a flag per feature, so a new notice can never inherit a
/// stale flag from an older one (which used to send a click to the wrong page).
/// </summary>
public enum CapsuleNoticeKind
{
    /// <summary>Nothing announced yet, or the last notice ended.</summary>
    None,
    /// <summary>A CPU or GPU usage or temperature alert.</summary>
    HardwareAlert,
    /// <summary>A CPU or GPU that stayed hot; the notice carries the Stats module it is about.</summary>
    SustainedHeat,
    AiUsage,
    Agenda,
    GameStats,
    DeviceBattery,
    Weather,
    Update,
    Welcome,
    Download,
    /// <summary>A new week started: last week's review is ready (the Week tab).</summary>
    WeekReview,
    /// <summary>A qadha fast is planned for tomorrow.</summary>
    Fasting,
    /// <summary>The internet connection was lost, came back, or keeps timing out (the Network page).</summary>
    Network,
    /// <summary>A quick timer of the Focus card ended.</summary>
    Timer,
    /// <summary>A currency pair reached the target set in the FX card.</summary>
    FxRate,
    /// <summary>A drive is almost full (the Drives page).</summary>
    LowDisk,
    /// <summary>Text from the phone is on the clipboard (Phone Drop).</summary>
    PhoneText,
    /// <summary>A habit is not ticked yet this evening (the Countdowns tab).</summary>
    Habit,
}

/// <summary>What a notice means; the color of its icon.</summary>
public enum NoticeTone
{
    /// <summary>For your information.</summary>
    Info,
    /// <summary>Something is done, or good again.</summary>
    Good,
    /// <summary>Something wants a look or an answer.</summary>
    Attention,
    /// <summary>Something is wrong.</summary>
    Problem,
}

/// <summary>The rules that depend only on the notice kind: when it needs hardware alerts on, the Hardware mute, and the tooltip.</summary>
public static class CapsuleNoticePolicy
{
    /// <summary>
    /// The hardware-alert family: shown only while hardware alerts are on, and dropped when they are turned off. Every other
    /// kind has its own switch.
    /// </summary>
    public static bool IsHardwareAlert(CapsuleNoticeKind kind) =>
        kind is CapsuleNoticeKind.None or CapsuleNoticeKind.HardwareAlert or CapsuleNoticeKind.SustainedHeat;

    /// <summary>Kinds that show only while hardware alerts are on: the hardware family. The first-run welcome has no such switch.</summary>
    public static bool NeedsHardwareAlerts(CapsuleNoticeKind kind) => IsHardwareAlert(kind);

    /// <summary>A download, a timer or text from the phone that the user started, and the fasting reminder (which follows the Prayer mute), ignore the Hardware mute.</summary>
    public static bool IgnoresHardwareMute(CapsuleNoticeKind kind) => kind is CapsuleNoticeKind.Download or CapsuleNoticeKind.Fasting or CapsuleNoticeKind.Timer or CapsuleNoticeKind.PhoneText;

    /// <summary>The tone of a notice that does not choose one itself.</summary>
    public static NoticeTone Tone(CapsuleNoticeKind kind) => kind switch
    {
        CapsuleNoticeKind.HardwareAlert or CapsuleNoticeKind.SustainedHeat or CapsuleNoticeKind.LowDisk => NoticeTone.Problem,
        CapsuleNoticeKind.AiUsage or CapsuleNoticeKind.DeviceBattery or CapsuleNoticeKind.Timer or CapsuleNoticeKind.Habit => NoticeTone.Attention,
        CapsuleNoticeKind.PhoneText or CapsuleNoticeKind.GameStats => NoticeTone.Good,
        _ => NoticeTone.Info,
    };

    private const string Separator = " · ";

    /// <summary>The two lines of a notice: what is before the first " · " is the title, the rest the smaller line under it.</summary>
    public static (string Title, string Detail) Lines(string? text)
    {
        text ??= "";
        int at = text.IndexOf(Separator, StringComparison.Ordinal);
        return at <= 0 ? (text, "") : (text[..at], text[(at + Separator.Length)..]);
    }

    /// <summary>The same notice as one line, for places with one line (the game capsule, Mochi's speech bubble).</summary>
    public static string OneLine(string title, string detail) => detail.Length == 0 ? title : title + Separator + detail;

    /// <summary>What a click does, as the notice's tooltip.</summary>
    public static string ToolTip(CapsuleNoticeKind kind, bool canInstallUpdate) => kind switch
    {
        CapsuleNoticeKind.Update => canInstallUpdate ? "Click to update MochiDock" : "Click to view update details",
        CapsuleNoticeKind.Welcome => "Hover or click to explore MochiDock",
        CapsuleNoticeKind.Download => "Open Downloads",
        CapsuleNoticeKind.WeekReview => "Open Week in review",
        CapsuleNoticeKind.Agenda => "Open Today",
        CapsuleNoticeKind.Weather => "Open Weather",
        CapsuleNoticeKind.Fasting => "Open Prayer",
        CapsuleNoticeKind.AiUsage => "Open AI Usage",
        CapsuleNoticeKind.DeviceBattery => "Open Battery",
        CapsuleNoticeKind.Network => "Open Network",
        CapsuleNoticeKind.Timer => "Open Focus",
        CapsuleNoticeKind.FxRate => "Open FX rates",
        CapsuleNoticeKind.LowDisk => "Open Drives",
        CapsuleNoticeKind.PhoneText => "Open Phone Drop",
        CapsuleNoticeKind.Habit => "Open Countdowns",
        _ => "Open Stats",
    };
}
