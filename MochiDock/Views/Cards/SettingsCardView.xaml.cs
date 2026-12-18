using System;
using System.Windows;
using System.Windows.Threading;
using MochiDock.Models;
using MochiDock.ViewModels;
using UserControl = System.Windows.Controls.UserControl;

namespace MochiDock.Views.Cards;

/// <summary>
/// The quick Settings tab of the dock: an action row (snooze, privacy screen, pin), then Alerts, Look, Privacy and a folded Tabs list, with section deep-links.
/// Everything else lives in the Advanced Settings window.
/// The view model owns the only <see cref="AppSettings"/> object; this card reads it for display and writes through
/// <see cref="MainViewModel.UpdateSettings"/>.
/// </summary>
public partial class SettingsCardView : UserControl
{
    private DispatcherTimer? _snoozeRefreshTimer;
    private bool _isLoadingPreferences;
    private MainViewModel? _subscribed;

    public SettingsCardView()
    {
        InitializeComponent();

        Loaded += (s, e) => { Subscribe(); ReloadAllSettings(); };

        IsVisibleChanged += (s, e) =>
        {
            if (IsVisible) ReloadAllSettings();
            else _snoozeRefreshTimer?.Stop();
        };

        Unloaded += (s, e) => { _snoozeRefreshTimer?.Stop(); Unsubscribe(); };
    }

    private MainViewModel? ViewModel => DataContext as MainViewModel;

    // Changes made in the Advanced Settings window or the tray show up here without reopening the tab.
    private void Subscribe()
    {
        if (ReferenceEquals(_subscribed, ViewModel)) return;
        Unsubscribe();
        _subscribed = ViewModel;
        if (_subscribed != null)
        {
            _subscribed.SettingsChanged += OnSettingsChanged;
            _subscribed.ResolutionChanged += OnResolutionChanged;
        }
    }

    private void Unsubscribe()
    {
        if (_subscribed != null)
        {
            _subscribed.SettingsChanged -= OnSettingsChanged;
            _subscribed.ResolutionChanged -= OnResolutionChanged;
        }
        _subscribed = null;
    }

    private void OnSettingsChanged(SettingsApply effects) => Dispatcher.BeginInvoke(LoadPreferences);
    private void OnResolutionChanged() => Dispatcher.BeginInvoke(UpdateResolutionUi);

    private void ReloadAllSettings()
    {
        if (ViewModel == null) return;
        LoadPreferences();
        StartSnoozeMonitor();
    }

    private void StartSnoozeMonitor()
    {
        _snoozeRefreshTimer?.Stop();
        _snoozeRefreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _snoozeRefreshTimer.Tick += (s, e) => UpdateSnoozeUi();
        _snoozeRefreshTimer.Start();
        UpdateSnoozeUi();
    }

    private void UpdateSnoozeUi()
    {
        long snoozeTicks = ViewModel?.Settings.SnoozeUntilTicks ?? 0;
        if (snoozeTicks > DateTime.Now.Ticks)
        {
            var until = new DateTime(snoozeTicks);
            var remaining = until - DateTime.Now;
            SnoozeTimeText.Text = $"{until:HH:mm} ({Math.Ceiling(remaining.TotalMinutes)}m left)";
            SnoozeActiveBanner.Visibility = Visibility.Visible;
            ClearSnoozeBtn.Visibility = Visibility.Visible;
        }
        else
        {
            SnoozeActiveBanner.Visibility = Visibility.Collapsed;
            ClearSnoozeBtn.Visibility = Visibility.Collapsed;
        }
    }

    private void LoadPreferences()
    {
        if (ViewModel == null) return;
        var settings = ViewModel.Settings;
        _isLoadingPreferences = true;
        try
        {
            MuteEmailCheck.IsChecked = settings.MuteEmail;
            MuteDiscordCheck.IsChecked = settings.MuteDiscord;
            MuteWhatsAppCheck.IsChecked = settings.MuteWhatsApp;
            MuteAppsCheck.IsChecked = settings.MuteApps;
            GamingDndCheck.IsChecked = settings.EnableGamingDnd;
            RemindersCheck.IsChecked = settings.EnableAgendaReminders;
            DesktopCompanionCheck.IsChecked = settings.EnableDesktopCompanion;

            string theme = MochiDock.Core.ThemePolicy.Normalize(settings.CapsuleTheme);
            ThemeMatchaRadio.IsChecked = theme == MochiDock.Core.ThemePolicy.Matcha;
            ThemeHojichaRadio.IsChecked = theme == MochiDock.Core.ThemePolicy.Hojicha;
            ThemeKuroNightRadio.IsChecked = theme == MochiDock.Core.ThemePolicy.KuroNight;
            ThemePenguinRadio.IsChecked = theme == MochiDock.Core.ThemePolicy.Penguin;
            ThemeClassicRadio.IsChecked = theme == MochiDock.Core.ThemePolicy.Default;
            string mascot = MochiDock.Core.MascotChoice.Normalize(settings.Mascot);
            MascotCombo.SelectedItem = MascotCombo.Items.OfType<System.Windows.Controls.ComboBoxItem>().FirstOrDefault(item => (item.Tag as string) == mascot)
                                       ?? MascotCombo.Items[0];

            bool notch = string.Equals(settings.DockStyle, "Notch", StringComparison.OrdinalIgnoreCase);
            DockNotchRadio.IsChecked = notch;
            DockFloatingRadio.IsChecked = !notch;
            string visMode = MochiDock.Core.DockVisibilityPolicy.Normalize(settings.DockVisibilityMode);
            foreach (var item in DockVisibilityCombo.Items)
            {
                if (item is System.Windows.Controls.ComboBoxItem cbi && string.Equals(cbi.Tag as string, visMode, StringComparison.OrdinalIgnoreCase))
                {
                    DockVisibilityCombo.SelectedItem = cbi;
                    break;
                }
            }
            UpdateQuickScaleText();
            UpdateSnoozeUi();
            UpdateTabsSummary(settings);
            UpdateResolutionUi();
        }
        finally
        {
            _isLoadingPreferences = false;
        }
    }

    private void UpdateTabsSummary(AppSettings settings)
    {
        // Every header tab's switch is a bool setting named in HeaderTabOrder, so a new tab is counted without touching this.
        var tabs = MochiDock.Core.HeaderTabOrder.All;
        int enabled = tabs.Count(t => typeof(AppSettings).GetProperty(t.SettingPropertyName)?.GetValue(settings) is true);
        TabsSummaryText.Text = $"{enabled} of {tabs.Count} shown";
    }

    // The Mascot dropdown mirrors the Mascot gallery in Advanced Settings: both save the same setting and both reload when it changes.
    private void Mascot_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _isLoadingPreferences) return;
        if (MascotCombo.SelectedItem is System.Windows.Controls.ComboBoxItem { Tag: string chosen })
            ViewModel?.ApplyMascotChoice(chosen);
    }

    private void ThemeRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _isLoadingPreferences) return;
        string chosen = ThemeMatchaRadio.IsChecked == true ? MochiDock.Core.ThemePolicy.Matcha
                      : ThemeHojichaRadio.IsChecked == true ? MochiDock.Core.ThemePolicy.Hojicha
                      : ThemeKuroNightRadio.IsChecked == true ? MochiDock.Core.ThemePolicy.KuroNight
                      : ThemePenguinRadio.IsChecked == true ? MochiDock.Core.ThemePolicy.Penguin
                      : MochiDock.Core.ThemePolicy.Default;
        ViewModel?.UpdateSettings(x => x.CapsuleTheme = chosen, SettingsApply.Theme);
    }

    private void DockVisibility_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _isLoadingPreferences || ViewModel == null) return;
        if (DockVisibilityCombo.SelectedItem is System.Windows.Controls.ComboBoxItem { Tag: string mode })
            ViewModel.ApplyDockVisibilityMode(mode);
    }

    private void UpdateQuickScaleText()
    {
        if (ViewModel is not { } vm) return;
        QuickScaleText.Text = vm.IsInterfaceScaleLimited ? $"{vm.InterfaceScalePercent}% (max {vm.EffectiveInterfaceScalePercent}%)" : $"{vm.InterfaceScalePercent}%";
        QuickScaleText.ToolTip = vm.IsInterfaceScaleLimited ? $"Limited to {vm.EffectiveInterfaceScalePercent}% on this display." : null;
    }

    private void UpdateChip_Click(object sender, RoutedEventArgs e) => MochiDock.Services.UiAsync.Fire(async () =>
    {
        if (ViewModel is not { } vm) return;
        // Checking gets the usual refresh feedback on the button; install and release page act directly.
        if (vm.Updates.ChipState == MochiDock.Core.UpdateChipState.Current && sender is System.Windows.Controls.Button button)
            await MochiDock.Controls.RefreshFeedback.RunAsync(button, () => vm.Updates.CheckAsync(manual: true));
        else await vm.Updates.ChipClickAsync();
    }, "SettingsCard");

    private void ScaleDown_Click(object sender, RoutedEventArgs e) => ViewModel?.StepInterfaceScale(-1);
    private void ScaleUp_Click(object sender, RoutedEventArgs e) => ViewModel?.StepInterfaceScale(1);

    private void DockStyle_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _isLoadingPreferences) return;
        string chosen = DockNotchRadio.IsChecked == true ? "Notch" : "Floating";
        ViewModel?.UpdateSettings(x => x.DockStyle = chosen, SettingsApply.Reposition);
    }

    private void NotificationSetting_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _isLoadingPreferences) return;
        bool muteEmail = MuteEmailCheck.IsChecked == true;
        bool muteDiscord = MuteDiscordCheck.IsChecked == true;
        bool muteWhatsApp = MuteWhatsAppCheck.IsChecked == true;
        bool muteApps = MuteAppsCheck.IsChecked == true;
        ViewModel?.UpdateSettings(x =>
        {
            x.MuteEmail = muteEmail;
            x.MuteDiscord = muteDiscord;
            x.MuteWhatsApp = muteWhatsApp;
            x.MuteApps = muteApps;
        }, SettingsApply.CapsuleRefresh);
    }

    private void DesktopCompanion_Changed(object sender, RoutedEventArgs e)
    {
        if (_isLoadingPreferences || ViewModel == null) return;
        bool on = DesktopCompanionCheck.IsChecked == true;
        ViewModel.UpdateSettings(s => s.EnableDesktopCompanion = on, SettingsApply.Companion);
    }

    private (int Width, int Height)? _quickNativeTarget;
    private (int Width, int Height)? _quickGamingTarget;

    private void UpdateResolutionUi()
    {
        if (ViewModel == null) return;
        var (current, native, gaming) = ViewModel.GetResolutionTargets();
        _quickNativeTarget = native;
        _quickGamingTarget = gaming;
        bool wasLoading = _isLoadingPreferences;
        _isLoadingPreferences = true;
        try
        {
            QuickNativeResRadio.IsEnabled = native != null;
            QuickNativeResRadio.Content = native is { } n ? $"Native ({n.Width}×{n.Height})" : "Native";
            QuickNativeResRadio.IsChecked = current != null && native != null && current == native;

            if (gaming is { } g)
            {
                QuickGamingResRadio.Visibility = Visibility.Visible;
                QuickGamingResRadio.Content = $"Gaming ({g.Width}×{g.Height})";
                QuickGamingResRadio.IsChecked = current != null && current == g;
                PickGamingResLink.Visibility = Visibility.Collapsed;
            }
            else
            {
                QuickGamingResRadio.Visibility = Visibility.Collapsed;
                QuickGamingResRadio.IsChecked = false;
                PickGamingResLink.Visibility = Visibility.Visible;
            }
        }
        finally
        {
            _isLoadingPreferences = wasLoading;
        }
    }

    private void QuickNativeRes_Checked(object sender, RoutedEventArgs e)
    {
        if (_isLoadingPreferences || ViewModel == null || _quickNativeTarget is not { } n) return;
        ViewModel.RequestResolutionPreset(n.Width, n.Height, $"Native ({n.Width}×{n.Height})");
    }

    private void QuickGamingRes_Checked(object sender, RoutedEventArgs e)
    {
        if (_isLoadingPreferences || ViewModel == null || _quickGamingTarget is not { } g) return;
        ViewModel.RequestResolutionPreset(g.Width, g.Height, $"Gaming ({g.Width}×{g.Height})");
    }

    private void QuickSetting_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _isLoadingPreferences) return;
        bool dnd = GamingDndCheck.IsChecked == true, reminders = RemindersCheck.IsChecked == true;
        ViewModel?.UpdateSettings(x => { x.EnableGamingDnd = dnd; x.EnableAgendaReminders = reminders; }, SettingsApply.Reminders | SettingsApply.CapsuleRefresh);
    }

    private void Snooze_Click(object sender, RoutedEventArgs e)
    {
        ViewModel?.SnoozeNotifications(TimeSpan.FromHours(1));
        UpdateSnoozeUi();
    }

    private void SnoozeLong_Click(object sender, RoutedEventArgs e)
    {
        ViewModel?.SnoozeNotifications(TimeSpan.FromHours(8));
        UpdateSnoozeUi();
    }

    private void ClearSnooze_Click(object sender, RoutedEventArgs e)
    {
        ViewModel?.SnoozeNotifications(TimeSpan.Zero);
        UpdateSnoozeUi();
    }

    private void RetryIntegrations_Click(object sender, RoutedEventArgs e) => MochiDock.Services.UiAsync.Fire(async () =>
    {
        if (ViewModel is { } vm && sender is System.Windows.Controls.Button button) await MochiDock.Controls.RefreshFeedback.RunAsync(button, vm.RetryIntegrations);
    }, "SettingsCard");

    private void BackFromSettings_Click(object sender, RoutedEventArgs e) => ViewModel?.ShowMedia();

    private void OpenAllSettings_Click(object sender, RoutedEventArgs e) => App.OpenSettings();

    private void OpenNotificationsSettings_Click(object sender, RoutedEventArgs e) => App.OpenSettings(MochiDock.Core.SettingsSections.Notifications);

    private void OpenAppearanceSettings_Click(object sender, RoutedEventArgs e) => App.OpenSettings(MochiDock.Core.SettingsSections.Appearance);

    private void OpenCalendarSettings_Click(object sender, RoutedEventArgs e) => App.OpenSettings(MochiDock.Core.SettingsSections.Calendar);

    private void OpenDisplaySettings_Click(object sender, RoutedEventArgs e) => App.OpenSettings(MochiDock.Core.SettingsSections.Display);

    private void OpenCapsuleSettings_Click(object sender, RoutedEventArgs e) => App.OpenSettings(MochiDock.Core.SettingsSections.Capsule);

    private void OpenPrivacySettings_Click(object sender, RoutedEventArgs e) => App.OpenSettings(MochiDock.Core.SettingsSections.Privacy);

    private void PrivacyScreen_Click(object sender, RoutedEventArgs e) => ViewModel?.RequestPrivacyScreen();

    private void OpenTaskbarSettings_Click(object sender, RoutedEventArgs e) => App.OpenSettings(MochiDock.Core.SettingsSections.Taskbar);

    private void OpenMascotSettings_Click(object sender, RoutedEventArgs e) => App.OpenSettings(MochiDock.Core.SettingsSections.Mascot);

    private void OpenTabsSettings_Click(object sender, RoutedEventArgs e) => App.OpenSettings(MochiDock.Core.SettingsSections.Tabs);

    private void OpenHealthSettings_Click(object sender, RoutedEventArgs e) => App.OpenSettings(MochiDock.Core.SettingsSections.Health);

    private void OpenGamingSettings_Click(object sender, RoutedEventArgs e) => App.OpenSettings(MochiDock.Core.SettingsSections.Gaming);
}
