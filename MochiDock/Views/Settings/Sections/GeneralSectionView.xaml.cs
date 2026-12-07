using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MochiDock.Core;
using MochiDock.Services;

namespace MochiDock.Views.Settings.Sections;

/// <summary>General options. Fullscreen and capture bind to the view model; the startup task is toggled through <see cref="StartupService"/>.</summary>
public partial class GeneralSectionView : SettingsSectionBase
{
    public GeneralSectionView() => InitializeComponent();

    protected override void LoadFromSettings()
    {
        StartupCheck.IsChecked = ViewModel?.Settings.StartWithWindows ?? false;

        // Labels carry today's date as the example, so rebuild them each time the page is shown.
        var chosenDate = DateDisplay.Parse(ViewModel?.Settings.DateFormat);
        DateFormatCombo.Items.Clear();
        foreach (var style in Enum.GetValues<DateStyle>())
            DateFormatCombo.Items.Add(new ComboBoxItem { Content = DateDisplay.Label(style, DateTime.Today), Tag = style });
        DateFormatCombo.SelectedItem = DateFormatCombo.Items.OfType<ComboBoxItem>().FirstOrDefault(i => i.Tag is DateStyle s && s == chosenDate);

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

            UpdatePinStatus();
        }
    }

    private void UpdatePinStatus()
    {
        bool hasPin = PrivacyScreenPolicy.HasPin(ViewModel?.Settings.PrivacyScreenPinHash);
        ClearPinButton.IsEnabled = hasPin;
        PrivacyPinStatusText.Text = hasPin
            ? "PIN active · Stored locally on this PC"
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
        if (!PrivacyScreenPolicy.IsValidPin(pin))
        {
            PrivacyPinRow.Validation = $"Enter {PrivacyScreenPolicy.MinPinLength} to {PrivacyScreenPolicy.MaxPinLength} digits (0–9).";
            return;
        }
        PrivacyPinRow.Validation = "";
        string hash = PrivacyScreenPolicy.HashPin(pin);
        PrivacyPinBox.Clear();
        ViewModel.UpdateSettings(x => x.PrivacyScreenPinHash = hash);
        UpdatePinStatus();
    }

    private void ClearPin_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        PrivacyPinRow.Validation = "";
        PrivacyPinBox.Clear();
        ViewModel.UpdateSettings(x => x.PrivacyScreenPinHash = "");
        UpdatePinStatus();
    }

    private void ActivatePrivacy_Click(object sender, RoutedEventArgs e) => ViewModel?.RequestPrivacyScreen();

    private void DateFormat_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || Loading) return;
        if (DateFormatCombo.SelectedItem is ComboBoxItem { Tag: DateStyle style }) ViewModel?.UpdateSettings(x => x.DateFormat = style.ToString());
    }

    private async void Startup_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        StartupRow.Validation = "";
        StartupCheck.IsEnabled = false;
        try
        {
            bool enabled = await StartupService.ToggleAsync();
            ViewModel.UpdateSettings(x => x.StartWithWindows = enabled);
        }
        catch (Exception ex)
        {
            AppLog.Warn("Settings", ex);
            StartupRow.Validation = "Could not change startup: " + ex.Message;
        }
        finally
        {
            StartupCheck.IsEnabled = true;
            StartupCheck.IsChecked = ViewModel.Settings.StartWithWindows;
        }
    }
}
