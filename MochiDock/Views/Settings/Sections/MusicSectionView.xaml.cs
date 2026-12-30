using System.Windows;
using MochiDock.Core;
using MochiDock.ViewModels;

namespace MochiDock.Views.Settings.Sections;

/// <summary>Lyrics and audio output options.</summary>
public partial class MusicSectionView : SettingsSectionBase
{
    public MusicSectionView()
    {
        InitializeComponent();
        foreach (int step in AudioMixer.VolumeScrollSteps)
            VolumeScrollStepCombo.Items.Add(new System.Windows.Controls.ComboBoxItem { Content = $"{step}%", Tag = step });
    }

    protected override void LoadFromSettings()
    {
        if (ViewModel == null) return;
        RefreshCycleDevices();
        int current = ViewModel.VolumeScrollStep;
        VolumeScrollStepCombo.SelectedItem = VolumeScrollStepCombo.Items
            .OfType<System.Windows.Controls.ComboBoxItem>()
            .FirstOrDefault(i => i.Tag is int v && v == current);
    }

    private void VolumeScrollStep_Changed(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (!IsLoaded || Loading || ViewModel == null) return;
        if (VolumeScrollStepCombo.SelectedItem is System.Windows.Controls.ComboBoxItem { Tag: int step })
            ViewModel.VolumeScrollStep = step;
    }

    private void RefreshAudioDevices_Click(object sender, RoutedEventArgs e) => RefreshCycleDevices();

    private void RefreshCycleDevices()
    {
        if (ViewModel == null) return;
        CycleDevicesPanel.Children.Clear();
        var devices = ViewModel.GetAudioDevices();
        if (devices.Count == 0)
        {
            CycleDevicesPanel.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = "No active playback devices found.",
                Style = TryFindResource("CardBodyText") as Style,
            });
            return;
        }

        var selected = new HashSet<string>(
            ViewModel.Settings.AudioCycleDeviceIds ?? Enumerable.Empty<string>(),
            StringComparer.OrdinalIgnoreCase);
        var checkStyle = TryFindResource("ModernDarkCheckBox") as Style;

        foreach (var d in devices)
        {
            var cb = new System.Windows.Controls.CheckBox
            {
                Content = d.IsDefault ? $"{d.Name} (current)" : d.Name,
                IsChecked = selected.Contains(d.Id),
                Tag = d.Id,
                Margin = new Thickness(0, 0, 0, 4),
            };
            if (checkStyle != null) cb.Style = checkStyle;
            cb.Checked += CycleDevice_Changed;
            cb.Unchecked += CycleDevice_Changed;
            CycleDevicesPanel.Children.Add(cb);
        }
    }

    private void CycleDevice_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || Loading || ViewModel == null) return;
        var ids = CycleDevicesPanel.Children
            .OfType<System.Windows.Controls.CheckBox>()
            .Where(cb => cb.IsChecked == true && cb.Tag is string id && !string.IsNullOrWhiteSpace(id))
            .Select(cb => (string)cb.Tag)
            .ToList();
        ViewModel.UpdateSettings(x => x.AudioCycleDeviceIds = ids);
    }

    private void Earlier_Click(object sender, RoutedEventArgs e) => ViewModel?.NudgeLyricsOffset(LyricOffset.StepMs);
    private void Later_Click(object sender, RoutedEventArgs e) => ViewModel?.NudgeLyricsOffset(-LyricOffset.StepMs);
    private void Reset_Click(object sender, RoutedEventArgs e) => ViewModel?.ResetLyricsOffset();
    private void SwitchAudio_Click(object sender, RoutedEventArgs e) => ViewModel?.SwitchNextAudioDevice();
}
