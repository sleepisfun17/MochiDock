using System.Windows;
using MochiDock.Core;
using MochiDock.ViewModels;

namespace MochiDock.Views.Settings.Sections;

/// <summary>
/// What the collapsed capsule shows (weather, next prayer, meeting countdown, pinned stats, ping while gaming) and how it is laid
/// out. Each switch refreshes the capsule through <see cref="SettingsApply.CapsuleRefresh"/>.
/// </summary>
public partial class CapsuleSectionView : SettingsSectionBase
{
    public CapsuleSectionView() => InitializeComponent();

    protected override void LoadFromSettings()
    {
        if (ViewModel is not { } vm) return;
        var s = vm.Settings;
        WeatherCheck.IsChecked = s.ShowWeatherInCapsule;
        PrayerCheck.IsChecked = s.ShowPrayerInCapsule;
        MeetingCheck.IsChecked = s.ShowMeetingCountdown;
        CountdownCheck.IsChecked = s.ShowCountdownInCapsule;
        PingCheck.IsChecked = s.ShowPingInGameCapsule;
        bool even = CapsuleClockLayout.Parse(s.CapsuleClockLayout) == CapsuleClockAlignment.EvenSpacing;
        ClockEvenRadio.IsChecked = even;
        ClockEdgesRadio.IsChecked = !even;
        if (!ScrollSpeedSlider.IsMouseCaptureWithin) ScrollSpeedSlider.Value = s.CapsuleScrollSpeed;
    }

    private void Option_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || Loading) return;
        bool weather = WeatherCheck.IsChecked == true, prayer = PrayerCheck.IsChecked == true,
             meeting = MeetingCheck.IsChecked == true, ping = PingCheck.IsChecked == true, countdown = CountdownCheck.IsChecked == true;
        ViewModel?.UpdateSettings(x =>
        {
            x.ShowWeatherInCapsule = weather;
            x.ShowPrayerInCapsule = prayer;
            x.ShowMeetingCountdown = meeting;
            x.ShowCountdownInCapsule = countdown;
            x.ShowPingInGameCapsule = ping;
        }, SettingsApply.CapsuleRefresh);
    }

    private void ClockLayout_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || Loading) return;
        string value = ClockEvenRadio.IsChecked == true ? nameof(CapsuleClockAlignment.EvenSpacing) : nameof(CapsuleClockAlignment.EqualEdges);
        ViewModel?.UpdateSettings(x => x.CapsuleClockLayout = value, SettingsApply.CapsuleRefresh);
    }

    private void ScrollSpeed_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsLoaded || Loading) return;
        ViewModel?.SetCapsuleScrollSpeed(ScrollSpeedSlider.Value);
    }
}
