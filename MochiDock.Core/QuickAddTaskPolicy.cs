namespace MochiDock.Core;

/// <summary>What the quick-add task hotkey does when pressed.</summary>
public enum QuickAddTaskAction
{
    /// <summary>Open the dock on Today with the task box focused.</summary>
    OpenToday,
    /// <summary>The Today tab is off, so there is no task box: show a short capsule notice instead.</summary>
    NeedsTodayTab,
    /// <summary>A game is running: do nothing, so the game keeps keyboard focus.</summary>
    IgnoreWhileGaming,
}

/// <summary>Rules for the optional global hotkey that opens Today ready to type a new task (off by default).</summary>
public static class QuickAddTaskPolicy
{
    public const string DefaultHotkey = "Ctrl+Alt+T";

    public const string NeedsTodayTabNotice = "Turn on the Today tab to add tasks";

    public static QuickAddTaskAction Decide(bool todayTabOn, bool gamingSessionActive) =>
        gamingSessionActive ? QuickAddTaskAction.IgnoreWhileGaming
        : todayTabOn ? QuickAddTaskAction.OpenToday
        : QuickAddTaskAction.NeedsTodayTab;
}
