using System.Windows.Threading;
using Microsoft.Win32;
using MochiDock.Core;
using MochiDock.ViewModels;
using MochiDock.Views;

namespace MochiDock.Services;

/// <summary>
/// Manages full-screen <see cref="PrivacyScreenWindow"/> overlays across all connected monitors.
/// </summary>
public sealed class PrivacyScreenController : IDisposable
{
    private readonly List<PrivacyScreenWindow> _windows = new();
    private PrivacyScreenWindow? _primaryWindow;
    private bool _hasPin;
    private Func<MonitorRect, bool, PrivacyScreenWindow>? _newWindow;
    private readonly OtherDisplaysService _otherDisplays = new();

    // While locked the cover is checked all the time: monitors that sleep look unplugged to Windows, which then moves and shrinks windows,
    // and they come back one by one, some after the last change Windows reports.
    private static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(1), CheckOftenEvery = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan CheckOftenFor = TimeSpan.FromSeconds(10), PinWaitsAtMost = TimeSpan.FromSeconds(2);
    private readonly DispatcherTimer _check = new() { Interval = CheckEvery };
    private readonly Func<IReadOnlyList<MonitorOption>> _displays;
    private long _oftenUntil;
    private long? _pinAskedAt;
    private bool _takeFocus;
    private string _layout = "";

    public PrivacyScreenController() : this(MultiMonitorHelper.ReadAllMonitors) { }

    internal PrivacyScreenController(Func<IReadOnlyList<MonitorOption>> displays)
    {
        _displays = displays;
        _check.Tick += (_, _) => Check();
    }

    internal IReadOnlyList<PrivacyScreenWindow> Windows => _windows;

    public bool IsActive => _windows.Count > 0;
    public event Action<bool>? ActiveChanged;

    public void Toggle(MainViewModel viewModel)
    {
        if (IsActive)
        {
            if (_hasPin) AskPin();
            else Dismiss();
            return;
        }

        Activate(viewModel);
    }

    public void Activate(MainViewModel viewModel)
    {
        if (IsActive) return;

        var settings = viewModel.Settings;
        string storedHash = settings.PrivacyScreenPinHash;
        bool hasPin = PrivacyScreenPolicy.HasPin(storedHash);
        var overlaySize = PrivacyScreenPolicy.ParseSize(settings.PrivacyScreenSize);

        var attempts = new PinAttempts();

        if (!Start((bounds, isPrimary) => new PrivacyScreenWindow(
                bounds: bounds,
                isPrimary: isPrimary,
                pureBlack: settings.PrivacyScreenPureBlack,
                hasPin: hasPin,
                theme: viewModel.CapsuleTheme,
                mascotChoice: settings.Mascot,
                onWakeRequested: () =>
                {
                    if (_hasPin) AskPin();
                    else Dismiss();
                },
                verifyPin: candidate => PrivacyScreenPolicy.VerifyPin(candidate, storedHash),
                onUnlocked: Dismiss,
                size: overlaySize,
                snapshotProvider: isPrimary && !settings.PrivacyScreenPureBlack ? () => BuildSnapshot(viewModel) : null,
                pinAttempts: attempts), hasPin, takeFocus: true)) return;
        _otherDisplays.Lock(OtherDisplays.ParseMode(settings.PrivacyScreenOtherDisplays));
    }

    /// <summary>Covers every display and keeps it covered until <see cref="Dismiss"/>. False when there is no display.</summary>
    internal bool Start(Func<MonitorRect, bool, PrivacyScreenWindow> newWindow, bool hasPin, bool takeFocus)
    {
        var monitors = _displays();
        if (monitors.Count == 0) return false;
        (_newWindow, _hasPin, _takeFocus, _pinAskedAt, _layout) = (newWindow, hasPin, takeFocus, null, "");
        CoverDisplays(monitors);
        SystemEvents.DisplaySettingsChanged += OnDisplaysChanged;
        _check.Interval = CheckEvery;
        _check.Start();
        if (takeFocus) _primaryWindow?.Activate();
        ActiveChanged?.Invoke(true);
        return true;
    }

    /// <summary>The displays turned on or changed: look often for a while.</summary>
    public void CheckOften()
    {
        if (!IsActive) return;
        _oftenUntil = Environment.TickCount64 + (long)CheckOftenFor.TotalMilliseconds;
        _check.Interval = CheckOftenEvery;
        Check();
    }

    /// <summary>Puts back whatever is no longer covered, and asks for the PIN once the main display is.</summary>
    internal void Check()
    {
        if (!IsActive) return;
        if (_check.Interval != CheckEvery && Environment.TickCount64 > _oftenUntil) _check.Interval = CheckEvery;
        try
        {
            // No display at all: they are asleep. The windows stay, and are put in place when a display is back.
            if (_displays() is { Count: > 0 } monitors) CoverDisplays(monitors);
        }
        catch (Exception ex) { AppLog.Warn("PrivacyScreen", ex); }
        // The wait has an end, so a display that never reports the right size cannot lock the user out.
        if (_pinAskedAt is { } asked && _primaryWindow is { } main &&
            (main.IsCovering || Environment.TickCount64 - asked > PinWaitsAtMost.TotalMilliseconds))
        {
            _pinAskedAt = null;
            main.ShowPinPrompt();
        }
    }

    internal void AskPin()
    {
        _pinAskedAt ??= Environment.TickCount64;
        Check();
    }

    /// <summary>One window per display. A display that went away takes its window with it, one that came back or was plugged in gets one.</summary>
    private void CoverDisplays(IReadOnlyList<MonitorOption> monitors)
    {
        if (_newWindow == null || monitors.Count == 0) return;
        var main = monitors.FirstOrDefault(m => m.IsPrimary) ?? monitors[0];
        var others = monitors.Where(m => m != main).ToList();
        string layout = string.Join(", ", monitors.Select(m => $"{m.Screen.Bounds.Width}x{m.Screen.Bounds.Height} at {m.Screen.Bounds.Left},{m.Screen.Bounds.Top}{(m == main ? " main" : "")}"));
        if (layout != _layout)
        {
            if (_layout.Length > 0) AppLog.Info("PrivacyScreen", $"Displays changed while locked: {layout} (was {_layout}).");
            _layout = layout;
        }

        if (_primaryWindow == null)
        {
            _primaryWindow = _newWindow(main.Screen.Bounds, true);
            _windows.Add(_primaryWindow);
            _primaryWindow.Show();
        }
        else if (Cover(_primaryWindow, main.Screen.Bounds) && _takeFocus) _primaryWindow.Activate();

        var black = _windows.Where(w => w != _primaryWindow).ToList();
        for (int i = 0; i < others.Count; i++)
        {
            if (i < black.Count) { Cover(black[i], others[i].Screen.Bounds); continue; }
            var win = _newWindow(others[i].Screen.Bounds, false);
            win.ShowActivated = false;   // a display that comes back must not take the keyboard from the PIN box
            _windows.Add(win);
            win.Show();
        }
        foreach (var extra in black.Skip(others.Count))
        {
            _windows.Remove(extra);
            extra.Close();
        }
    }

    /// <summary>Puts the window on its display and above everything. True when it was not there.</summary>
    private static bool Cover(PrivacyScreenWindow window, MonitorRect bounds)
    {
        bool sameDisplay = window.Bounds == bounds, repaired = !sameDisplay || !window.IsCovering;
        if (sameDisplay && repaired) AppLog.Warn("PrivacyScreen", $"The privacy screen no longer covered {bounds.Width}x{bounds.Height} at {bounds.Left},{bounds.Top}; it is put back.");
        window.Cover(bounds);
        return repaired;
    }

    private void OnDisplaysChanged(object? sender, EventArgs e) =>
        System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            CheckOften();
        });

    /// <summary>For the Test button in Settings.</summary>
    public Task<string> TestOtherDisplaysAsync(OtherDisplaysMode mode) => _otherDisplays.TestAsync(mode);

    /// <summary>Puts back displays a crash left dimmed or off.</summary>
    public void RestoreDisplaysLeftOver() => _otherDisplays.RestoreLeftOver();

    public void Dismiss()
    {
        if (_windows.Count == 0) return;
        SystemEvents.DisplaySettingsChanged -= OnDisplaysChanged;
        _check.Stop();
        _pinAskedAt = null;
        _otherDisplays.Unlock();
        _newWindow = null;
        var copy = _windows.ToArray();
        _windows.Clear();
        _primaryWindow = null;

        foreach (var win in copy)
        {
            try { win.Close(); }
            catch (Exception ex) { AppLog.Warn("PrivacyScreen", ex); }
        }
        ActiveChanged?.Invoke(false);
    }

    public void Dispose()
    {
        Dismiss();
        _otherDisplays.Dispose();
    }

    private static PrivacyScreenSnapshot BuildSnapshot(MainViewModel vm)
    {
        var s = vm.Settings;

        MochiDock.Models.WeatherInfo? weatherInfo = s.PrivacyScreenShowWeather ? vm.WeatherInfo : null;
        string weatherText = "";
        if (s.PrivacyScreenShowWeather && !string.IsNullOrWhiteSpace(vm.WeatherDisplayText) &&
            !vm.WeatherDisplayText.StartsWith("Loading", StringComparison.OrdinalIgnoreCase) &&
            !vm.WeatherDisplayText.StartsWith("--", StringComparison.Ordinal))
        {
            string cond = !string.IsNullOrWhiteSpace(vm.WeatherConditionText) &&
                          !vm.WeatherConditionText.StartsWith("Checking", StringComparison.OrdinalIgnoreCase)
                ? $" · {vm.WeatherConditionText}"
                : "";
            weatherText = $"{vm.WeatherDisplayText}{cond}";
        }
        string prayerText = s.PrivacyScreenShowNextPrayer && s.EnablePrayerTimes && !string.IsNullOrWhiteSpace(vm.PrayerBadgeText)
            ? vm.PrayerBadgeText
            : "";
        string meetingText = s.PrivacyScreenShowNextMeeting && !string.IsNullOrWhiteSpace(vm.PrivacyMeetingText)
            ? vm.PrivacyMeetingText
            : "";

        string mediaText = "";
        MochiDock.Models.MediaInfo? song = null;
        if (s.PrivacyScreenShowMedia && vm.CurrentMedia is { IsPlaying: true } media && !string.IsNullOrWhiteSpace(media.Title))
        {
            song = media;
            mediaText = string.IsNullOrWhiteSpace(media.Artist) ? media.Title : $"{media.Title} — {media.Artist}";
        }

        var inputs = new List<PrivacyNotificationInput>();
        if (s.PrivacyScreenShowWhatsApp)
        {
            foreach (var m in vm.WhatsApp.Messages)
            {
                if (m.IsFromMe) continue;
                string sender = string.IsNullOrWhiteSpace(m.SenderName) ? m.Sender : m.SenderName;
                inputs.Add(new PrivacyNotificationInput("WhatsApp", "WhatsApp", sender, m.Message, m.Timestamp, "#25D366"));
            }
        }
        if (s.PrivacyScreenShowEmail)
        {
            foreach (var m in vm.Email.Messages)
            {
                string title = string.IsNullOrWhiteSpace(m.Subject) ? m.Sender : $"{m.Sender} — {m.Subject}";
                inputs.Add(new PrivacyNotificationInput("Email", "Email", title, m.BodyPreview, m.ReceivedTime, "#4DA3FF"));
            }
        }
        if (s.PrivacyScreenShowDiscord)
        {
            foreach (var m in vm.Discord.Messages)
                inputs.Add(new PrivacyNotificationInput("Discord", "Discord", m.Sender, m.Message, m.Timestamp, "#7289DA"));
        }
        if (s.PrivacyScreenShowApps)
        {
            foreach (var m in vm.RecentAppMessages)
            {
                string app = string.IsNullOrWhiteSpace(m.AppName) ? "App" : m.AppName;
                string title = string.IsNullOrWhiteSpace(m.Title) ? app : m.Title;
                inputs.Add(new PrivacyNotificationInput("Apps", app, title, m.Message, m.Timestamp, "#F5A623"));
            }
        }

        var detail = PrivacyScreenPolicy.ParseNotificationDetail(s.PrivacyScreenNotificationDetail);
        var projection = PrivacyScreenPolicy.BuildNotifications(inputs, detail, maxCards: 6);

        var (meetings, moreMeetings) = s.PrivacyScreenShowNextMeeting && vm.CalendarFeed?.Events is { Count: > 0 } events
            ? PrivacyDay.Meetings(events, DateTime.Now, s.ShowMeetingCountdown)
            : ([], 0);
        var (prayers, prayerHeading) = prayerText.Length > 0 && vm.CurrentPrayerSchedule is { } schedule ? BuildPrayers(schedule, prayerText) : ([], "");

        return new PrivacyScreenSnapshot(weatherInfo, weatherText, prayerText, meetingText, mediaText, projection, detail)
        {
            SongTitle = song?.Title ?? "",
            SongArtist = song?.Artist ?? "",
            AlbumArt = song?.AlbumArt,
            WeatherDetails = weatherInfo?.PrivacyDetailsText ?? "",
            Song = song == null ? null : () => (song.Duration > TimeSpan.Zero ? song.PositionSeconds / song.DurationSeconds : null, vm.CurrentLyricLine),
            Hours = weatherInfo?.HourlyList.Take(5).ToList() ?? [],
            Meetings = meetings,
            MoreMeetings = moreMeetings,
            Prayers = prayers,
            PrayerHeading = prayerHeading,
        };
    }

    private static (IReadOnlyList<PrivacyPrayerRow> Rows, string Heading) BuildPrayers(MochiDock.Models.PrayerSchedule schedule, string badge)
    {
        string remaining = schedule.NextPrayerInstant is { } at ? TaskbarReadouts.FormatPrayerCountdown(at - schedule.NowUtc) : "";
        var today = new[] { schedule.Fajr, schedule.Dhuhr, schedule.Asr, schedule.Maghrib, schedule.Isha };
        var rows = PrivacyDay.Prayers(today.Select(p => (p.Name, p.Time, p.IsPassed, p.IsNext)),
            schedule.NextPrayer is { } next ? (next.Name, next.Time) : null, remaining);
        // Shortly before iftar or imsak the badge says that instead of the next prayer.
        return (rows, badge == $"{schedule.NextPrayer?.Name} {remaining}" ? "Prayer" : $"Prayer · {badge}");
    }
}
