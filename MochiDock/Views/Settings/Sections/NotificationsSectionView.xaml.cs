using System.Linq;
using System;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using MochiDock.Core;
using MochiDock.ViewModels;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using TextBox = System.Windows.Controls.TextBox;
using UserControl = System.Windows.Controls.UserControl;
using ComboBox = System.Windows.Controls.ComboBox;

namespace MochiDock.Views.Settings.Sections;

/// <summary>
/// Notifications: sounds and mutes, snooze and quiet hours, automatic quiet, the summary when quiet ends, and how pop-ups appear.
/// Gaming Do Not Disturb is here too. Reminders are in Calendar, and the watched apps in Discord and Other Apps.
/// </summary>
public partial class NotificationsSectionView : SettingsSectionBase
{
    private readonly DispatcherTimer _snoozeTimer = new() { Interval = TimeSpan.FromSeconds(5) };

    public NotificationsSectionView()
    {
        InitializeComponent();
        _snoozeTimer.Tick += (s, e) => UpdateSnoozeText();
        Loaded += (s, e) => _snoozeTimer.Start();
        Unloaded += (s, e) => _snoozeTimer.Stop();
    }

    private static void SetText(TextBox box, string text) { if (!box.IsKeyboardFocused) box.Text = text; }

    protected override void LoadFromSettings()
    {
        var vm = ViewModel;
        if (vm == null) return;
        var settings = vm.Settings;
        {
            MuteEmailCheck.IsChecked = settings.MuteEmail;
            MuteDiscordCheck.IsChecked = settings.MuteDiscord;
            MuteAppsCheck.IsChecked = settings.MuteApps;
            MuteWhatsAppCheck.IsChecked = settings.MuteWhatsApp;
            QuietHoursCheck.IsChecked = settings.QuietHoursEnabled;
            SetText(QuietStartBox, settings.QuietHoursStart ?? "");
            SetText(QuietEndBox, settings.QuietHoursEnd ?? "");
            SetText(FocusLengthBox, vm.FocusMinutes.ToString(CultureInfo.InvariantCulture));
            SetText(LongFocusBox, vm.LongFocusMinutes.ToString(CultureInfo.InvariantCulture));
            SetText(BreakLengthBox, vm.FocusBreakMinutes.ToString(CultureInfo.InvariantCulture));
            AutoBreakCheck.IsChecked = settings.AutoStartFocusBreak;
            MinimalNoticeCheck.IsChecked = !settings.AutoExpandNotificationsOnArrival;
            AutoQuietMeetingsCheck.IsChecked = settings.AutoQuietDuringMeetings;
            AutoQuietFocusCheck.IsChecked = settings.AutoQuietDuringFocus;
            AutoQuietFullScreenCheck.IsChecked = settings.AutoQuietDuringFullScreen;
            QuietSummaryCheck.IsChecked = settings.ShowQuietSummary;
            OvernightGreetingCheck.IsChecked = settings.EnableOvernightGreeting;
            WeekNoticeCheck.IsChecked = settings.WeekReviewNotice;
            HabitReminderCheck.IsChecked = settings.EnableHabitReminder;
            SetText(HabitTimeBox, settings.HabitReminderTime);
            HabitTimeBox.IsEnabled = settings.EnableHabitReminder;
            GamingDndCheck.IsChecked = settings.EnableGamingDnd;
            AllowList.ItemsSource = settings.GamingAllowList.ToList();
        }
        UpdateSnoozeText();
    }

    private void Option_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || Loading) return;
        bool muteEmail = MuteEmailCheck.IsChecked == true, muteDiscord = MuteDiscordCheck.IsChecked == true, muteApps = MuteAppsCheck.IsChecked == true, muteWhatsApp = MuteWhatsAppCheck.IsChecked == true;
        bool dnd = GamingDndCheck.IsChecked == true;
        bool quiet = QuietHoursCheck.IsChecked == true, autoExpand = MinimalNoticeCheck.IsChecked != true;
        bool greeting = OvernightGreetingCheck.IsChecked == true, weekNotice = WeekNoticeCheck.IsChecked == true, habits = HabitReminderCheck.IsChecked == true;
        bool quietMeetings = AutoQuietMeetingsCheck.IsChecked == true, quietFocus = AutoQuietFocusCheck.IsChecked == true;
        bool quietFullScreen = AutoQuietFullScreenCheck.IsChecked == true, quietSummary = QuietSummaryCheck.IsChecked == true;
        bool autoBreak = AutoBreakCheck.IsChecked == true;
        ViewModel?.UpdateSettings(x =>
        {
            x.AutoStartFocusBreak = autoBreak;
            x.MuteEmail = muteEmail;
            x.MuteDiscord = muteDiscord;
            x.MuteApps = muteApps;
            x.MuteWhatsApp = muteWhatsApp;
            x.QuietHoursEnabled = quiet;
            x.AutoExpandNotificationsOnArrival = autoExpand;
            x.EnableOvernightGreeting = greeting;
            x.WeekReviewNotice = weekNotice;
            x.EnableHabitReminder = habits;
            x.AutoQuietDuringMeetings = quietMeetings;
            x.AutoQuietDuringFocus = quietFocus;
            x.AutoQuietDuringFullScreen = quietFullScreen;
            x.ShowQuietSummary = quietSummary;
            x.EnableGamingDnd = dnd;
        }, SettingsApply.Reposition | SettingsApply.CapsuleRefresh);
    }

    // ---- Notifications while gaming: the let-through list ---------------------------------------------------------------

    private void AllowWhatsApp_Click(object sender, RoutedEventArgs e) => AllowAddRow.Validation = ViewModel?.AllowLastWhatsAppWhileGaming() ?? "";

    private void AllowDiscord_Click(object sender, RoutedEventArgs e)
    {
        string message = ViewModel?.AllowDiscordWhileGaming(AllowDiscordBox.Text) ?? "";
        AllowAddRow.Validation = message;
        if (message.Length == 0) AllowDiscordBox.Text = "";
    }

    private void AllowDiscord_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter) return;
        AllowDiscord_Click(sender, e);
        e.Handled = true;
    }

    private void RemoveAllow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: GamingAllowEntry entry }) ViewModel?.RemoveGamingAllow(entry);
    }

    private void Quiet_LostFocus(object sender, RoutedEventArgs e) => CommitQuietHours();

    private void Quiet_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter) return;
        CommitQuietHours();
        e.Handled = true;
    }

    private void HabitTime_LostFocus(object sender, RoutedEventArgs e) => CommitHabitTime();

    private void HabitTime_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter) return;
        CommitHabitTime();
        e.Handled = true;
    }

    private void CommitHabitTime()
    {
        if (!IsLoaded || Loading || ViewModel == null) return;
        string saved = ViewModel.Settings.HabitReminderTime, time = saved;
        HabitTimeRow.Validation = Normalize(HabitTimeBox, HabitTimeRow, ref time, saved);
        if (time != saved) ViewModel.UpdateSettings(x => x.HabitReminderTime = time, SettingsApply.None);
    }

    // Each time is committed on its own so one bad value never blocks the other; an invalid one keeps its last good value.
    private void CommitQuietHours()
    {
        if (!IsLoaded || Loading || ViewModel == null) return;
        var settings = ViewModel.Settings;
        string start = settings.QuietHoursStart, end = settings.QuietHoursEnd;
        QuietStartRow.Validation = Normalize(QuietStartBox, QuietStartRow, ref start, settings.QuietHoursStart);
        QuietEndRow.Validation = Normalize(QuietEndBox, QuietEndRow, ref end, settings.QuietHoursEnd);
        if (start == settings.QuietHoursStart && end == settings.QuietHoursEnd) return;
        ViewModel.UpdateSettings(x => { x.QuietHoursStart = start; x.QuietHoursEnd = end; }, SettingsApply.None);
    }

    private static string Normalize(TextBox box, SettingRow row, ref string value, string lastGood)
    {
        if (!SettingsValidation.TryParseTimeOfDay(box.Text, out var time))
            return $"Use a 24-hour time such as 22:00, 2200 or 22. Keeping {lastGood}.";
        value = MochiDock.Core.TimeInput.Format(time);
        box.Text = value;
        return "";
    }

    private void Focus_LostFocus(object sender, RoutedEventArgs e) => CommitFocusLengths();

    private void Focus_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter) return;
        CommitFocusLengths();
        e.Handled = true;
    }

    // As with the quiet hours: an invalid length keeps its last good value and does not block the others.
    private void CommitFocusLengths()
    {
        if (!IsLoaded || Loading || ViewModel is not { } vm) return;
        int Read(TextBox box, SettingRow row, int max, int lastGood)
        {
            int? minutes = FocusLengths.Parse(box.Text, max);
            row.Validation = minutes == null ? $"Use whole minutes from 1 to {max}. Keeping {lastGood}." : "";
            if (minutes is { } good) box.Text = good.ToString(CultureInfo.InvariantCulture);
            return minutes ?? lastGood;
        }
        vm.SetFocusLengths(Read(FocusLengthBox, FocusLengthRow, FocusLengths.MaxFocus, vm.FocusMinutes),
            Read(LongFocusBox, LongFocusRow, FocusLengths.MaxFocus, vm.LongFocusMinutes),
            Read(BreakLengthBox, BreakLengthRow, FocusLengths.MaxBreak, vm.FocusBreakMinutes));
    }

    private void Snooze1_Click(object sender, RoutedEventArgs e) => Snooze(TimeSpan.FromHours(1));
    private void Snooze8_Click(object sender, RoutedEventArgs e) => Snooze(TimeSpan.FromHours(8));
    private void ClearSnooze_Click(object sender, RoutedEventArgs e) => Snooze(TimeSpan.Zero);

    private void Snooze(TimeSpan duration)
    {
        ViewModel?.SnoozeNotifications(duration);
        UpdateSnoozeText();
    }

    private void UpdateSnoozeText()
    {
        long ticks = ViewModel?.Settings.SnoozeUntilTicks ?? 0;
        bool active = ticks > DateTime.Now.Ticks;
        ClearSnoozeBtn.IsEnabled = active;
        if (!active) { SnoozeStatusText.Text = "Not snoozed."; return; }
        var until = new DateTime(ticks);
        SnoozeStatusText.Text = $"Snoozed until {until:HH:mm} ({Math.Ceiling((until - DateTime.Now).TotalMinutes)} min left)";
    }
}
