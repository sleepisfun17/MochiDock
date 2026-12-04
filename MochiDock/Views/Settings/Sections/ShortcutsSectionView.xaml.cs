using System.Windows;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.ViewModels;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace MochiDock.Views.Settings.Sections;

/// <summary>
/// Every global keyboard shortcut in one place: privacy screen, quick-add task, cycle audio output, toggle resolution and the
/// window sizes. Each is a tick to turn it on and a box that records the keys pressed (<see cref="HotkeyCapture"/>). The dock
/// window registers them on <see cref="SettingsApply.Hotkey"/> and reports a key it could not get in the matching *Problem.
/// </summary>
public partial class ShortcutsSectionView : SettingsSectionBase
{
    public ShortcutsSectionView() => InitializeComponent();

    protected override void LoadFromSettings()
    {
        if (ViewModel is not { } vm) return;
        var s = vm.Settings;

        PrivacyCheck.IsChecked = s.EnablePrivacyScreenHotkey;
        PrivacyBox.Text = HotkeyCapture.Display(s.PrivacyScreenHotkey);
        PrivacyBox.IsEnabled = s.EnablePrivacyScreenHotkey;
        PrivacyRow.Validation = vm.PrivacyScreenHotkeyProblem;

        QuickAddCheck.IsChecked = s.EnableQuickAddTaskHotkey;
        QuickAddBox.Text = HotkeyCapture.Display(s.QuickAddTaskHotkey);
        QuickAddBox.IsEnabled = s.EnableQuickAddTaskHotkey;
        QuickAddRow.Validation = QuickAddValidation(vm);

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
        bool privacy = PrivacyCheck.IsChecked == true, quickAdd = QuickAddCheck.IsChecked == true,
             audio = AudioCheck.IsChecked == true, resolution = ResolutionCheck.IsChecked == true;
        ViewModel.UpdateSettings(x =>
        {
            x.EnablePrivacyScreenHotkey = privacy;
            x.EnableQuickAddTaskHotkey = quickAdd;
            x.EnableAudioSwitchHotkey = audio;
            x.EnableResolutionHotkey = resolution;
        }, SettingsApply.Hotkey);
    }

    // ---- The four single shortcuts: record, then save when the keys changed ---------------------------------------------

    private void PrivacyBox_PreviewKeyDown(object sender, KeyEventArgs e) =>
        Record(e, text => ViewModel!.UpdateSettings(x => x.PrivacyScreenHotkey = text, SettingsApply.Hotkey),
            ViewModel?.Settings.PrivacyScreenHotkey, problem => PrivacyRow.Validation = problem);

    private void QuickAddBox_PreviewKeyDown(object sender, KeyEventArgs e) =>
        Record(e, text => ViewModel!.UpdateSettings(x => x.QuickAddTaskHotkey = text, SettingsApply.Hotkey),
            ViewModel?.Settings.QuickAddTaskHotkey, problem => QuickAddRow.Validation = problem);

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

    private void PrivacyReset_Click(object sender, RoutedEventArgs e) =>
        ViewModel?.UpdateSettings(x => x.PrivacyScreenHotkey = PrivacyScreenPolicy.DefaultHotkey, SettingsApply.Hotkey);

    private void QuickAddReset_Click(object sender, RoutedEventArgs e) =>
        ViewModel?.UpdateSettings(x => x.QuickAddTaskHotkey = QuickAddTaskPolicy.DefaultHotkey, SettingsApply.Hotkey);

    private void AudioReset_Click(object sender, RoutedEventArgs e) =>
        ViewModel?.UpdateSettings(x => x.AudioSwitchHotkey = AudioMixer.DefaultSwitchHotkey, SettingsApply.Hotkey);

    private void ResolutionReset_Click(object sender, RoutedEventArgs e) =>
        ViewModel?.UpdateSettings(x => x.ResolutionHotkey = HotkeyParser.Default, SettingsApply.Hotkey);
}
