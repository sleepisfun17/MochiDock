using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MochiDock.Core;
using MochiDock.Services;
using MochiDock.ViewModels;

namespace MochiDock.Views.Settings.Sections;

/// <summary>Privacy: hide in full-screen apps, screen capture exclusion, the privacy screen and its shortcut.</summary>
public partial class PrivacySectionView : SettingsSectionBase
{
    private readonly PinEntry _pinEntry = new();

    public PrivacySectionView()
    {
        InitializeComponent();
        // A PIN typed only once is forgotten when the page closes.
        Unloaded += (_, _) => { _pinEntry.Reset(); PrivacyPinBox.Clear(); };
    }

    protected override void LoadFromSettings()
    {
        if (ViewModel != null)
        {
            var s = ViewModel.Settings;
            PrivacyStyleBlackRadio.IsChecked = s.PrivacyScreenPureBlack;
            PrivacyStyleClockRadio.IsChecked = !s.PrivacyScreenPureBlack;
            PrivacyOverlayOptionsPanel.IsEnabled = !s.PrivacyScreenPureBlack;

            var size = PrivacyScreenPolicy.ParseSize(s.PrivacyScreenSize);
            PrivacySizeSmallRadio.IsChecked = size == PrivacyScreenSize.Small;
            PrivacySizeMediumRadio.IsChecked = size == PrivacyScreenSize.Medium;
            PrivacySizeLargeRadio.IsChecked = size == PrivacyScreenSize.Large;

            string detailTag = PrivacyScreenPolicy.NormalizeNotificationDetail(s.PrivacyScreenNotificationDetail);
            PrivacyNotifDetailCombo.SelectedItem = PrivacyNotifDetailCombo.Items.OfType<ComboBoxItem>()
                .FirstOrDefault(i => string.Equals(i.Tag as string, detailTag, StringComparison.OrdinalIgnoreCase));

            PrivacyShowWhatsAppCheck.IsChecked = s.PrivacyScreenShowWhatsApp;
            PrivacyShowEmailCheck.IsChecked = s.PrivacyScreenShowEmail;
            PrivacyShowDiscordCheck.IsChecked = s.PrivacyScreenShowDiscord;
            PrivacyShowAppsCheck.IsChecked = s.PrivacyScreenShowApps;
            PrivacyShowMediaCheck.IsChecked = s.PrivacyScreenShowMedia;
            PrivacyShowWeatherCheck.IsChecked = s.PrivacyScreenShowWeather;
            PrivacyShowPrayerCheck.IsChecked = s.PrivacyScreenShowNextPrayer;
            PrivacyShowMeetingCheck.IsChecked = s.PrivacyScreenShowNextMeeting;

            PrivacyCheck.IsChecked = s.EnablePrivacyScreenHotkey;
            PrivacyBox.Text = HotkeyCapture.Display(s.PrivacyScreenHotkey);
            PrivacyBox.IsEnabled = s.EnablePrivacyScreenHotkey;
            PrivacyRow.Validation = ViewModel.PrivacyScreenHotkeyProblem;

            UpdatePinStatus();

            var others = OtherDisplays.ParseMode(s.PrivacyScreenOtherDisplays);
            if (_shownOthers != others) ShowOtherDisplays(others);
        }
    }

    private OtherDisplaysMode? _shownOthers;

    internal void ShowOtherDisplays(OtherDisplaysMode mode)
    {
        _shownOthers = mode;
        OtherDisplaysCombo.SelectedItem = OtherDisplaysCombo.Items.OfType<ComboBoxItem>().First(i => (string)i.Tag == mode.ToString());
        OtherDisplaysTestButton.Visibility = mode == OtherDisplaysMode.Black ? Visibility.Collapsed : Visibility.Visible;
        OtherDisplaysStatusText.Visibility = OtherDisplaysTestButton.Visibility;
        OtherDisplaysStatusText.Text = mode == OtherDisplaysMode.Off
            ? "Test this first. Some monitors move your windows when they switch off, or need their power button to come back."
            : "Lowers the monitor's own brightness and puts it back when you unlock.";
    }

    private void OtherDisplays_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || Loading || ViewModel == null) return;
        if (OtherDisplaysCombo.SelectedItem is not ComboBoxItem { Tag: string mode }) return;
        ViewModel.UpdateSettings(x => x.PrivacyScreenOtherDisplays = mode);
        ShowOtherDisplays(OtherDisplays.ParseMode(mode));
    }

    private void OtherDisplaysTest_Click(object sender, RoutedEventArgs e) => MochiDock.Services.UiAsync.Fire(async () =>
    {
        if (ViewModel?.OtherDisplaysTest is not { } test || _shownOthers is not { } mode) return;
        OtherDisplaysTestButton.IsEnabled = OtherDisplaysCombo.IsEnabled = false;
        OtherDisplaysStatusText.Text = "Testing…";
        try { OtherDisplaysStatusText.Text = await test(mode); }
        catch (Exception ex)
        {
            AppLog.Warn("PrivacyScreen", ex);
            OtherDisplaysStatusText.Text = "The test did not work. Details are in the log.";
        }
        finally { OtherDisplaysTestButton.IsEnabled = OtherDisplaysCombo.IsEnabled = true; }
    }, "PrivacyScreen");

    private void UpdatePinStatus()
    {
        bool hasPin = PrivacyScreenPolicy.HasPin(ViewModel?.Settings.PrivacyScreenPinHash);
        ClearPinButton.IsEnabled = hasPin || _pinEntry.Confirming;
        SetPinButton.Content = _pinEntry.Confirming ? "Confirm" : "Set PIN";
        ClearPinButton.Content = _pinEntry.Confirming ? "Cancel" : "Clear";
        PrivacyPinStatusText.Text = _pinEntry.Confirming ? "Type the same PIN again"
            : hasPin ? "PIN active · Stored locally on this PC"
            : "No PIN set · Click or press Esc to wake";
    }

    private void PrivacyStyle_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || Loading || ViewModel == null) return;
        bool pureBlack = PrivacyStyleBlackRadio.IsChecked == true;
        PrivacyOverlayOptionsPanel.IsEnabled = !pureBlack;
        ViewModel.UpdateSettings(x => x.PrivacyScreenPureBlack = pureBlack);
    }

    private void PrivacySize_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || Loading || ViewModel == null) return;
        if (sender is System.Windows.Controls.RadioButton { Tag: string size })
            ViewModel.UpdateSettings(x => x.PrivacyScreenSize = size);
    }

    private void PrivacyNotifDetail_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || Loading || ViewModel == null) return;
        if (PrivacyNotifDetailCombo.SelectedItem is ComboBoxItem { Tag: string detail })
            ViewModel.UpdateSettings(x => x.PrivacyScreenNotificationDetail = detail);
    }

    private void PrivacyContent_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || Loading || ViewModel == null) return;
        ViewModel.UpdateSettings(x =>
        {
            x.PrivacyScreenShowWhatsApp = PrivacyShowWhatsAppCheck.IsChecked == true;
            x.PrivacyScreenShowEmail = PrivacyShowEmailCheck.IsChecked == true;
            x.PrivacyScreenShowDiscord = PrivacyShowDiscordCheck.IsChecked == true;
            x.PrivacyScreenShowApps = PrivacyShowAppsCheck.IsChecked == true;
            x.PrivacyScreenShowMedia = PrivacyShowMediaCheck.IsChecked == true;
            x.PrivacyScreenShowWeather = PrivacyShowWeatherCheck.IsChecked == true;
            x.PrivacyScreenShowNextPrayer = PrivacyShowPrayerCheck.IsChecked == true;
            x.PrivacyScreenShowNextMeeting = PrivacyShowMeetingCheck.IsChecked == true;
        });
    }

    private void SetPin_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        string pin = PrivacyPinBox.Password;
        var step = _pinEntry.Next(pin);
        PrivacyPinRow.Validation = step switch
        {
            PinEntryStep.Invalid => $"Enter {PrivacyScreenPolicy.MinPinLength} to {PrivacyScreenPolicy.MaxPinLength} digits (0–9).",
            PinEntryStep.Different => "The two PINs were different, so nothing changed. Start again.",
            _ => "",
        };
        if (step != PinEntryStep.Invalid) PrivacyPinBox.Clear();
        if (step == PinEntryStep.Confirmed)
        {
            string hash = PrivacyScreenPolicy.HashPin(pin);
            ViewModel.UpdateSettings(x => x.PrivacyScreenPinHash = hash);
        }
        else PrivacyPinBox.Focus();
        UpdatePinStatus();
    }

    private void PrivacyPinBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter) return;
        e.Handled = true;
        SetPin_Click(sender, e);
    }

    private void ClearPin_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        PrivacyPinRow.Validation = "";
        PrivacyPinBox.Clear();
        if (_pinEntry.Confirming) _pinEntry.Reset();   // Cancel: the PIN that is set stays
        else ViewModel.UpdateSettings(x => x.PrivacyScreenPinHash = "");
        UpdatePinStatus();
    }

    private void ActivatePrivacy_Click(object sender, RoutedEventArgs e) => ViewModel?.RequestPrivacyScreen();

    private void Toggle_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || Loading || ViewModel == null) return;
        bool on = PrivacyCheck.IsChecked == true;
        ViewModel.UpdateSettings(x => x.EnablePrivacyScreenHotkey = on, SettingsApply.Hotkey);
    }

    private void PrivacyBox_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        var text = HotkeyCapture.Read(e, out var problem);
        if (ViewModel == null) return;
        if (problem != null) { PrivacyRow.Validation = problem; return; }
        if (text == null) return;
        if (!string.Equals(text, ViewModel.Settings.PrivacyScreenHotkey, StringComparison.Ordinal))
            ViewModel.UpdateSettings(x => x.PrivacyScreenHotkey = text, SettingsApply.Hotkey);
        else Refresh();
    }

    private void PrivacyReset_Click(object sender, RoutedEventArgs e) =>
        ViewModel?.UpdateSettings(x => x.PrivacyScreenHotkey = PrivacyScreenPolicy.DefaultHotkey, SettingsApply.Hotkey);
}
