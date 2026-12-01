using System.Windows;
using MochiDock.Core;
using MochiDock.ViewModels;

namespace MochiDock.Views.Settings.Sections;

/// <summary>Lyrics and audio output options.</summary>
public partial class MusicSectionView : SettingsSectionBase
{
    public MusicSectionView() => InitializeComponent();

    protected override void LoadFromSettings()
    {
        if (ViewModel == null) return;
        EnableAudioHotkeyCheck.IsChecked = ViewModel.Settings.EnableAudioSwitchHotkey;
        AudioHotkeyBox.Text = ViewModel.Settings.AudioSwitchHotkey;
        AudioHotkeyRow.Validation = ViewModel.AudioSwitchHotkeyProblem;
    }

    private void Earlier_Click(object sender, RoutedEventArgs e) => ViewModel?.NudgeLyricsOffset(LyricOffset.StepMs);
    private void Later_Click(object sender, RoutedEventArgs e) => ViewModel?.NudgeLyricsOffset(-LyricOffset.StepMs);
    private void Reset_Click(object sender, RoutedEventArgs e) => ViewModel?.ResetLyricsOffset();
    private void SwitchAudio_Click(object sender, RoutedEventArgs e) => ViewModel?.SwitchNextAudioDevice();

    private void EnableAudioHotkey_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || Loading || ViewModel == null) return;
        bool on = EnableAudioHotkeyCheck.IsChecked == true;
        ViewModel.UpdateSettings(x => x.EnableAudioSwitchHotkey = on, SettingsApply.Hotkey);
        AudioHotkeyRow.Validation = ViewModel.AudioSwitchHotkeyProblem;
    }

    private void AudioHotkey_LostFocus(object sender, RoutedEventArgs e) => CommitAudioHotkey();

    private void AudioHotkey_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter) { CommitAudioHotkey(); e.Handled = true; }
    }

    private void CommitAudioHotkey()
    {
        if (ViewModel == null) return;
        if (!HotkeyParser.TryParse(AudioHotkeyBox.Text, out var parsed, out string? error))
        {
            AudioHotkeyRow.Validation = error ?? "";
            return;
        }
        AudioHotkeyBox.Text = parsed.Text;
        ViewModel.UpdateSettings(x => x.AudioSwitchHotkey = parsed.Text, SettingsApply.Hotkey);
        AudioHotkeyRow.Validation = ViewModel.AudioSwitchHotkeyProblem;
    }
}
