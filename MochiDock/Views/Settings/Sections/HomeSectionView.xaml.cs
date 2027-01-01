using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MochiDock.Core;
using MochiDock.Services;
using MochiDock.ViewModels;
using Button = System.Windows.Controls.Button;
using ComboBox = System.Windows.Controls.ComboBox;

namespace MochiDock.Views.Settings.Sections;

public partial class HomeSectionView : SettingsSectionBase
{
    public HomeSectionView()
    {
        InitializeComponent();
        foreach (var preset in InterfaceScale.Presets)
            SizeCombo.Items.Add(new ComboBoxItem { Content = $"{preset}%", Tag = preset });
    }

    public event Action<string>? SectionRequested;

    protected override void LoadFromSettings()
    {
        var vm = ViewModel;
        if (vm == null) return;
        var s = vm.Settings;

        ThemeCombo.SelectedItem = ThemeCombo.Items.Cast<ComboBoxItem>()
            .FirstOrDefault(i => string.Equals(i.Tag as string, s.CapsuleTheme, StringComparison.OrdinalIgnoreCase))
            ?? ThemeCombo.Items[0];

        DockStyleCombo.SelectedItem = DockStyleCombo.Items.Cast<ComboBoxItem>()
            .FirstOrDefault(i => string.Equals(i.Tag as string, s.DockStyle, StringComparison.OrdinalIgnoreCase))
            ?? DockStyleCombo.Items[0];

        VisibilityCombo.SelectedItem = VisibilityCombo.Items.Cast<ComboBoxItem>()
            .FirstOrDefault(i => (string)i.Tag == DockVisibilityPolicy.Parse(s.DockVisibilityMode).ToString());
        SizeCombo.SelectedItem = SizeCombo.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (int)i.Tag == vm.InterfaceScalePercent);
        MuteWhatsAppCheck.IsChecked = s.MuteWhatsApp;
        MuteEmailCheck.IsChecked = s.MuteEmail;
        MuteDiscordCheck.IsChecked = s.MuteDiscord;
        MuteAppsCheck.IsChecked = s.MuteApps;
        UpdateSnoozeText();
        StartupCheck.IsChecked = s.StartWithWindows;
        SoundsCheck.IsChecked = s.EnableSounds;
        GamingDndCheck.IsChecked = s.EnableGamingDnd;
        PinStatsCheck.IsChecked = vm.IsStatsPinnedToCapsule;
    }

    private void Theme_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (Loading || ViewModel == null || ThemeCombo.SelectedItem is not ComboBoxItem { Tag: string theme }) return;
        ViewModel.UpdateSettings(x => x.CapsuleTheme = theme, SettingsApply.Theme);
    }

    private void DockStyle_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (Loading || ViewModel == null || DockStyleCombo.SelectedItem is not ComboBoxItem { Tag: string style }) return;
        ViewModel.UpdateSettings(x => x.DockStyle = style, SettingsApply.Reposition);
    }

    private void Startup_Click(object sender, RoutedEventArgs e) => MochiDock.Services.UiAsync.Fire(async () =>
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
    }, "Settings");

    private void Visibility_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (Loading || VisibilityCombo.SelectedItem is not ComboBoxItem { Tag: string mode }) return;
        ViewModel?.ApplyDockVisibilityMode(mode);
    }

    private void Size_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (Loading || ViewModel == null || SizeCombo.SelectedItem is not ComboBoxItem { Tag: int percent }) return;
        ViewModel.InterfaceScalePercent = percent;
    }

    private void Position_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string preset } && DockVisibilityPolicy.PresetHorizontalRatio(preset) is { } ratio)
            ViewModel?.UpdateSettings(x => x.IslandHorizontalRatio = ratio, SettingsApply.Reposition);
    }

    private void Mute_Click(object sender, RoutedEventArgs e)
    {
        if (Loading || ViewModel == null) return;
        bool wa = MuteWhatsAppCheck.IsChecked == true, mail = MuteEmailCheck.IsChecked == true,
             discord = MuteDiscordCheck.IsChecked == true, apps = MuteAppsCheck.IsChecked == true;
        ViewModel.UpdateSettings(x => { x.MuteWhatsApp = wa; x.MuteEmail = mail; x.MuteDiscord = discord; x.MuteApps = apps; }, SettingsApply.CapsuleRefresh);
    }

    private void Snooze_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string hours }) return;
        ViewModel?.SnoozeNotifications(TimeSpan.FromHours(int.Parse(hours, System.Globalization.CultureInfo.InvariantCulture)));
        UpdateSnoozeText();
    }

    private void UpdateSnoozeText()
    {
        long ticks = ViewModel?.Settings.SnoozeUntilTicks ?? 0;
        SnoozeText.Text = ticks > DateTime.Now.Ticks ? $"Until {new DateTime(ticks):HH:mm}" : "";
    }

    private void Sounds_Changed(object sender, RoutedEventArgs e)
    {
        if (Loading || ViewModel == null) return;
        bool on = SoundsCheck.IsChecked == true;
        ViewModel.UpdateSettings(x => x.EnableSounds = on);
    }

    private void GamingDnd_Changed(object sender, RoutedEventArgs e)
    {
        if (Loading || ViewModel == null) return;
        bool on = GamingDndCheck.IsChecked == true;
        ViewModel.UpdateSettings(x => x.EnableGamingDnd = on);
    }

    private void PinStats_Changed(object sender, RoutedEventArgs e)
    {
        if (Loading || ViewModel == null) return;
        ViewModel.IsStatsPinnedToCapsule = PinStatsCheck.IsChecked == true;
    }

    private void Navigate_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string sectionId })
            SectionRequested?.Invoke(sectionId);
    }
}
