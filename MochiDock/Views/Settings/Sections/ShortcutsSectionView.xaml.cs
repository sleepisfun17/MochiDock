using System.Windows;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.ViewModels;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace MochiDock.Views.Settings.Sections;

/// <summary>
/// The global keyboard shortcuts (the privacy screen one is on the Privacy page): quick-add task, text from the screen, microphone mute, cycle audio
/// output, toggle resolution and the window sizes. Each is a tick to turn it on and a box that records the keys pressed (<see cref="HotkeyCapture"/>). The dock
/// window registers them on <see cref="SettingsApply.Hotkey"/> and reports a key it could not get in the matching *Problem.
/// </summary>
public partial class ShortcutsSectionView : SettingsSectionBase
{
    public ShortcutsSectionView() => InitializeComponent();

    protected override void LoadFromSettings()
    {
        if (ViewModel is not { } vm) return;
        var s = vm.Settings;

        QuickAddCheck.IsChecked = s.EnableQuickAddTaskHotkey;
        QuickAddBox.Text = HotkeyCapture.Display(s.QuickAddTaskHotkey);
        QuickAddBox.IsEnabled = s.EnableQuickAddTaskHotkey;
        QuickAddRow.Validation = QuickAddValidation(vm);

        ScreenTextCheck.IsChecked = s.EnableScreenTextHotkey;
        ScreenTextBox.Text = HotkeyCapture.Display(s.ScreenTextHotkey);
        ScreenTextBox.IsEnabled = s.EnableScreenTextHotkey;
        ScreenTextRow.Validation = vm.ScreenTextHotkeyProblem;

        MicCheck.IsChecked = s.EnableMicMuteHotkey;
        MicBox.Text = HotkeyCapture.Display(s.MicMuteHotkey);
        MicBox.IsEnabled = s.EnableMicMuteHotkey;
        MicRow.Validation = vm.MicMuteHotkeyProblem;
        MicIconCheck.IsChecked = s.ShowMicMutedIcon;

        AudioCheck.IsChecked = s.EnableAudioSwitchHotkey;
        AudioBox.Text = HotkeyCapture.Display(s.AudioSwitchHotkey);
        AudioBox.IsEnabled = s.EnableAudioSwitchHotkey;
        AudioRow.Validation = vm.AudioSwitchHotkeyProblem;

        ResolutionCheck.IsChecked = s.EnableResolutionHotkey;
        ResolutionBox.Text = HotkeyCapture.Display(s.ResolutionHotkey);
        ResolutionBox.IsEnabled = s.EnableResolutionHotkey;

        LoadWindowSizes(s);
    }

    // The quick-add shortcut also needs the Today tab, which is said in the same place as a key Windows refused.
    private static string QuickAddValidation(MainViewModel vm)
    {
        if (!string.IsNullOrEmpty(vm.QuickAddTaskHotkeyProblem)) return vm.QuickAddTaskHotkeyProblem;
        return vm.Settings.EnableQuickAddTaskHotkey && !vm.ShowTodayTab
            ? "The Today tab is off, so the shortcut only shows a notice. Turn it on in Tabs & Modules."
            : "";
    }

    private void Toggle_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || Loading || ViewModel == null) return;
        bool quickAdd = QuickAddCheck.IsChecked == true, screenText = ScreenTextCheck.IsChecked == true, mic = MicCheck.IsChecked == true,
             audio = AudioCheck.IsChecked == true, resolution = ResolutionCheck.IsChecked == true;
        ViewModel.UpdateSettings(x =>
        {
            x.EnableQuickAddTaskHotkey = quickAdd;
            x.EnableScreenTextHotkey = screenText;
            x.EnableMicMuteHotkey = mic;
            x.EnableAudioSwitchHotkey = audio;
            x.EnableResolutionHotkey = resolution;
        }, SettingsApply.Hotkey);
    }

    private void MicIcon_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || Loading) return;
        bool show = MicIconCheck.IsChecked == true;
        ViewModel?.UpdateSettings(x => x.ShowMicMutedIcon = show, SettingsApply.CapsuleRefresh);
    }

    // ---- The single shortcuts: record, then save when the keys changed ---------------------------------------------

    private void QuickAddBox_PreviewKeyDown(object sender, KeyEventArgs e) =>
        Record(e, text => ViewModel!.UpdateSettings(x => x.QuickAddTaskHotkey = text, SettingsApply.Hotkey),
            ViewModel?.Settings.QuickAddTaskHotkey, problem => QuickAddRow.Validation = problem);

    private void ScreenTextBox_PreviewKeyDown(object sender, KeyEventArgs e) =>
        Record(e, text => ViewModel!.UpdateSettings(x => x.ScreenTextHotkey = text, SettingsApply.Hotkey),
            ViewModel?.Settings.ScreenTextHotkey, problem => ScreenTextRow.Validation = problem);

    private void MicBox_PreviewKeyDown(object sender, KeyEventArgs e) =>
        Record(e, text => ViewModel!.UpdateSettings(x => x.MicMuteHotkey = text, SettingsApply.Hotkey),
            ViewModel?.Settings.MicMuteHotkey, problem => MicRow.Validation = problem);

    private void AudioBox_PreviewKeyDown(object sender, KeyEventArgs e) =>
        Record(e, text => ViewModel!.UpdateSettings(x => x.AudioSwitchHotkey = text, SettingsApply.Hotkey),
            ViewModel?.Settings.AudioSwitchHotkey, problem => AudioRow.Validation = problem);

    private void ResolutionBox_PreviewKeyDown(object sender, KeyEventArgs e) =>
        Record(e, text => ViewModel!.UpdateSettings(x => x.ResolutionHotkey = text, SettingsApply.Hotkey),
            ViewModel?.Settings.ResolutionHotkey, problem => ViewModel!.ResolutionHotkeyProblem = problem);

    private void Record(KeyEventArgs e, Action<string> save, string? current, Action<string> showProblem)
    {
        var text = HotkeyCapture.Read(e, out var problem);
        if (ViewModel == null) return;
        if (problem != null) { showProblem(problem); return; }
        if (text == null) return;
        if (!string.Equals(text, current, StringComparison.Ordinal)) save(text);
        else Refresh();
    }

    private void QuickAddReset_Click(object sender, RoutedEventArgs e) =>
        ViewModel?.UpdateSettings(x => x.QuickAddTaskHotkey = QuickAddTaskPolicy.DefaultHotkey, SettingsApply.Hotkey);

    private void ScreenTextReset_Click(object sender, RoutedEventArgs e) =>
        ViewModel?.UpdateSettings(x => x.ScreenTextHotkey = ScreenSelection.DefaultHotkey, SettingsApply.Hotkey);

    private void MicReset_Click(object sender, RoutedEventArgs e) =>
        ViewModel?.UpdateSettings(x => x.MicMuteHotkey = MicMute.DefaultHotkey, SettingsApply.Hotkey);

    private void AudioReset_Click(object sender, RoutedEventArgs e) =>
        ViewModel?.UpdateSettings(x => x.AudioSwitchHotkey = AudioMixer.DefaultSwitchHotkey, SettingsApply.Hotkey);

    private void ResolutionReset_Click(object sender, RoutedEventArgs e) =>
        ViewModel?.UpdateSettings(x => x.ResolutionHotkey = HotkeyParser.Default, SettingsApply.Hotkey);
}
