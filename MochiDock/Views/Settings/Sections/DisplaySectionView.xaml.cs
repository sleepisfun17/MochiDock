using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MochiDock.Core;
using MochiDock.Services;
using MochiDock.ViewModels;
using ComboBox = System.Windows.Controls.ComboBox;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace MochiDock.Views.Settings.Sections;

public partial class DisplaySectionView : SettingsSectionBase
{
    private readonly AmdCustomResolutionViewModel _amdVm = new();
    private IReadOnlyList<GamingResolutionOption> _options = Array.Empty<GamingResolutionOption>();
    private (int Width, int Height) _native;
    private string? _displayKey;

    public DisplaySectionView()
    {
        InitializeComponent();
        foreach (int minutes in OledCarePolicy.DimAfterChoices)
            OledDimCombo.Items.Add(new ComboBoxItem { Content = minutes == 0 ? "Never" : $"After {minutes} min", Tag = minutes });
        AmdEntriesList.ItemsSource = _amdVm.Entries;
        AmdWidthBox.Text = _amdVm.WidthInput;
        AmdHeightBox.Text = _amdVm.HeightInput;
        AmdRefreshBox.Text = _amdVm.RefreshRateInput;
        _amdVm.DriverRestarted += OnAmdDriverRestarted;
        _amdVm.PropertyChanged += (_, _) => SyncAmdUi();
    }

    protected override void LoadFromSettings()
    {
        var vm = ViewModel;
        if (vm == null) return;
        var settings = vm.Settings;
        OledCareCheck.IsChecked = settings.OledCareEnabled;
        int dimAfter = OledCarePolicy.NormalizeDimAfterMinutes(settings.OledDimAfterMinutes);
        OledDimCombo.SelectedItem = OledDimCombo.Items.OfType<ComboBoxItem>().FirstOrDefault(i => i.Tag is int m && m == dimAfter);
        OledDimRow.IsEnabled = settings.OledCareEnabled;
        if (!PreferredBox.IsKeyboardFocused) PreferredBox.Text = settings.PreferredGamingResolution ?? "";
        RefreshDisplay(settings);
        if (!_amdVm.IsBusy && !_amdVm.HasPendingChanges)
        {
            _amdVm.Refresh();
            SyncAmdUi();
        }
    }

    private void RefreshDisplay(MochiDock.Models.AppSettings settings)
    {
        var screen = MultiMonitorHelper.GetTargetScreen(settings.TargetMonitor);
        var service = new DisplayResolutionService();
        var modes = service.GetSupportedModes(screen?.DeviceName);
        var current = service.GetCurrentMode(screen?.DeviceName);
        string key = string.Join(",", modes.Select(m => $"{m.Width}x{m.Height}").Distinct()) + "|" + screen?.DeviceName;

        if (modes.Count == 0)
        {
            _native = (0, 0);
            _options = Array.Empty<GamingResolutionOption>();
            DetectedText.Text = "Could not read this display's modes.";
            ResNativeButton.Visibility = ResGamingButton.Visibility = QuickPickRow.Visibility = Visibility.Collapsed;
            _displayKey = null;
            return;
        }
        ResNativeButton.Visibility = QuickPickRow.Visibility = Visibility.Visible;

        _native = DisplayResolutionPolicy.PickNative(modes.Select(m => (m.Width, m.Height)), 0, 0);
        int nativeRefresh = modes.Where(m => m.Width == _native.Width && m.Height == _native.Height).Select(m => m.RefreshRate).DefaultIfEmpty(0).Max();
        string curRefresh = current?.RefreshRate > 0 ? $" @ {current.RefreshRate} Hz" : "";
        DetectedText.Text = $"{current?.Width ?? _native.Width}×{current?.Height ?? _native.Height}{curRefresh} now · native {DisplayResolutionPolicy.FormatLabel(_native.Width, _native.Height)}" + (nativeRefresh > 0 ? $" · {nativeRefresh} Hz" : "");
        ResNativeButton.Content = $"Native {_native.Width}×{_native.Height}";

        if (key != _displayKey)
        {
            _displayKey = key;
            _options = GamingResolutionOptions.Build(modes.Select(m => (m.Width, m.Height)));
            SizeCombo.Items.Clear();
            foreach (var size in GamingResolutionOptions.Sizes(_options))
                SizeCombo.Items.Add(new ComboBoxItem { Content = $"{size.SizeName} ({size.TierHeight})", Tag = size.TierHeight });
        }

        var preferred = GamingResolutionOptions.Resolve(_options, _native, settings.PreferredGamingResolution);
        MochiDock.Controls.TextBoxHint.SetText(PreferredBox, preferred == null ? "none" : $"auto: {preferred.Value}");
        ResGamingButton.Visibility = preferred == null ? Visibility.Collapsed : Visibility.Visible;
        if (preferred != null) ResGamingButton.Content = $"Gaming {preferred.Width}×{preferred.Height}";
        PreferredRow.Validation = preferred == null && DisplayResolutionPolicy.TryParse(settings.PreferredGamingResolution, out var pw, out var ph)
            ? $"This display does not offer {pw}x{ph}. Pick a size and shape above."
            : "";
        SyncPickers(preferred);
    }

    private void SyncPickers(GamingResolutionOption? option)
    {
        bool wasLoading = Loading;
        Loading = true;
        try
        {
            SizeCombo.SelectedItem = option == null ? null : SizeCombo.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (int)i.Tag == option.TierHeight);
            FillAspects(option?.TierHeight);
            AspectCombo.SelectedItem = option == null ? null : AspectCombo.Items.Cast<ComboBoxItem>().FirstOrDefault(i => i.Tag is GamingResolutionOption o && o.Value == option.Value);
        }
        finally { Loading = wasLoading; }
    }

    private void FillAspects(int? tierHeight)
    {
        AspectCombo.Items.Clear();
        if (tierHeight is not { } tier) return;
        foreach (var o in GamingResolutionOptions.AspectsFor(_options, tier))
            AspectCombo.Items.Add(new ComboBoxItem { Content = $"{o.Aspect} · {o.Width}×{o.Height}", Tag = o });
    }

    private void Size_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (Loading || SizeCombo.SelectedItem is not ComboBoxItem { Tag: int tier }) return;
        FillAspects(tier);
        var parsed = ParsedPreferred();
        var shape = DisplayResolutionPolicy.GetAspectRatio(parsed.Width, parsed.Height);
        var pick = AspectCombo.Items.Cast<ComboBoxItem>().FirstOrDefault(i => i.Tag is GamingResolutionOption o && o.Aspect == shape)
                   ?? AspectCombo.Items.Cast<ComboBoxItem>().FirstOrDefault();
        if (pick != null) AspectCombo.SelectedItem = pick;
    }

    private void Aspect_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (Loading || AspectCombo.SelectedItem is not ComboBoxItem { Tag: GamingResolutionOption option }) return;
        PreferredBox.Text = option.Value;
        CommitPreferred();
    }

    private (int Width, int Height) ParsedPreferred() =>
        DisplayResolutionPolicy.TryParse(PreferredBox.Text, out var w, out var h) ? (w, h) : (0, 0);

    private void ResNative_Click(object sender, RoutedEventArgs e)
    {
        if (_native.Width > 0) ViewModel?.RequestResolutionPreset(_native.Width, _native.Height, DisplayResolutionPolicy.FormatLabel(_native.Width, _native.Height, isNative: true));
    }

    private void ResGaming_Click(object sender, RoutedEventArgs e)
    {
        var option = GamingResolutionOptions.Resolve(_options, _native, ViewModel?.Settings.PreferredGamingResolution);
        if (option != null) ViewModel?.RequestResolutionPreset(option.Width, option.Height, DisplayResolutionPolicy.FormatLabel(option.Width, option.Height));
    }

    private void Preferred_LostFocus(object sender, RoutedEventArgs e) => CommitPreferred();

    private void Preferred_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter) return;
        CommitPreferred();
        e.Handled = true;
    }

    private void CommitPreferred()
    {
        if (!IsLoaded || Loading || ViewModel == null) return;
        var settings = ViewModel.Settings;
        PreferredRow.Validation = "";
        if (string.IsNullOrWhiteSpace(PreferredBox.Text))
        {
            if (!string.IsNullOrEmpty(settings.PreferredGamingResolution))
                ViewModel.UpdateSettings(x => x.PreferredGamingResolution = "", SettingsApply.None);
            return;
        }
        if (!DisplayResolutionPolicy.TryParse(PreferredBox.Text, out int width, out int height))
        {
            PreferredRow.Validation = $"Use width x height, for example 1920x1080. Keeping {settings.PreferredGamingResolution}.";
            return;
        }
        var screen = MultiMonitorHelper.GetTargetScreen(settings.TargetMonitor);
        var modes = new DisplayResolutionService().GetSupportedModes(screen?.DeviceName);
        if (modes.Count > 0 && !modes.Any(m => m.Width == width && m.Height == height))
        {
            PreferredRow.Validation = $"This display does not offer {width}x{height}. Keeping {settings.PreferredGamingResolution}.";
            return;
        }
        string value = $"{width}x{height}";
        PreferredBox.Text = value;
        if (!string.Equals(value, settings.PreferredGamingResolution, StringComparison.Ordinal))
            ViewModel.UpdateSettings(x => x.PreferredGamingResolution = value, SettingsApply.None);
    }

    private void SyncAmdUi()
    {
        AmdAdapterText.Text = _amdVm.AdapterName;
        AmdSubkeyText.Text = _amdVm.RegistryPath;
        AmdEmptyText.Visibility = _amdVm.Entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        bool canEdit = _amdVm.IsAdapterFound && !_amdVm.IsBusy;
        Preset2304Button.IsEnabled = canEdit;
        Preset1920Button.IsEnabled = canEdit;
        Preset1728Button.IsEnabled = canEdit;
        AmdAddButton.IsEnabled = canEdit;
        AmdApplyButton.IsEnabled = canEdit;
        AmdDeleteButton.IsEnabled = canEdit && AmdEntriesList.SelectedItem != null;
        AmdRestoreButton.IsEnabled = canEdit && _amdVm.HasBackup;
        AmdSwitchModeButton.IsEnabled = !_amdVm.IsBusy && AmdEntriesList.SelectedItem != null;

        AmdStatusText.Text = _amdVm.StatusMessage;
        AmdStatusText.SetResourceReference(
            TextBlock.ForegroundProperty,
            _amdVm.IsStatusError ? "IslandNegativeBrush" : (_amdVm.RestartRequired ? "IslandWarningBrush" : "IslandSecondaryInkBrush"));
        AmdRebootButton.Visibility = _amdVm.RestartRequired ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnAmdDriverRestarted()
    {
        if (ViewModel != null) RefreshDisplay(ViewModel.Settings);
    }

    private void AmdRefresh_Click(object sender, RoutedEventArgs e)
    {
        _amdVm.Refresh();
        SyncAmdUi();
    }

    private void AmdPreset2304_Click(object sender, RoutedEventArgs e)
    {
        _amdVm.AddPreset(AmdCustomResolutionCodec.Presets[0]);
        SyncAmdUi();
    }

    private void AmdPreset1920_Click(object sender, RoutedEventArgs e)
    {
        _amdVm.AddPreset(AmdCustomResolutionCodec.Presets[1]);
        SyncAmdUi();
    }

    private void AmdPreset1728_Click(object sender, RoutedEventArgs e)
    {
        _amdVm.AddPreset(AmdCustomResolutionCodec.Presets[2]);
        SyncAmdUi();
    }

    private void AmdAdd_Click(object sender, RoutedEventArgs e)
    {
        _amdVm.WidthInput = AmdWidthBox.Text;
        _amdVm.HeightInput = AmdHeightBox.Text;
        _amdVm.RefreshRateInput = AmdRefreshBox.Text;
        _amdVm.AddFromInputs();
        SyncAmdUi();
    }

    private void AmdEntriesList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _amdVm.SelectedEntry = AmdEntriesList.SelectedItem as AmdCustomResolutionEntry;
        SyncAmdUi();
    }

    private void AmdDelete_Click(object sender, RoutedEventArgs e)
    {
        _amdVm.SelectedEntry = AmdEntriesList.SelectedItem as AmdCustomResolutionEntry;
        _amdVm.DeleteSelected();
        SyncAmdUi();
    }

    private void AmdApply_Click(object sender, RoutedEventArgs e) => UiAsync.Fire(async () =>
    {
        await _amdVm.ApplyAndRestartAsync();
        SyncAmdUi();
    }, "DisplaySettings");

    private void AmdRestore_Click(object sender, RoutedEventArgs e) => UiAsync.Fire(async () =>
    {
        await _amdVm.RestoreBackupAsync();
        SyncAmdUi();
    }, "DisplaySettings");

    private void AmdSwitchMode_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        if (AmdEntriesList.SelectedItem is not AmdCustomResolutionEntry entry) return;

        var screen = MultiMonitorHelper.GetTargetScreen(ViewModel.Settings.TargetMonitor);
        var service = new DisplayResolutionService();
        bool ok = entry.RefreshRate > 0
            ? service.ApplyResolution(entry.Width, entry.Height, entry.RefreshRate, updateRegistry: true, screen?.DeviceName)
            : service.ApplyResolution(entry.Width, entry.Height, screen?.DeviceName);

        if (ok)
        {
            ViewModel.RequestResolutionPreset(entry.Width, entry.Height, DisplayResolutionPolicy.FormatLabel(entry.Width, entry.Height));
            RefreshDisplay(ViewModel.Settings);
            var actual = service.GetCurrentMode(screen?.DeviceName);
            AmdStatusText.Text = actual != null
                ? $"Switched active display to {actual.Width}×{actual.Height} @ {actual.RefreshRate} Hz."
                : $"Switched active display to {entry.Summary}.";
            AmdStatusText.SetResourceReference(TextBlock.ForegroundProperty, "IslandSecondaryInkBrush");
        }
        else
        {
            AmdStatusText.Text = $"Windows has not exposed {entry.ResolutionLabel} yet. Click Apply & Restart GPU Driver and ensure GPU Scaling is enabled in AMD Adrenalin.";
            AmdStatusText.SetResourceReference(TextBlock.ForegroundProperty, "IslandNegativeBrush");
        }
    }

    private void AmdReboot_Click(object sender, RoutedEventArgs e)
    {
        if (!MochiDock.Views.MochiDialog.Confirm(new MochiDock.Views.DialogSpec("Restart PC?",
                "Restart Windows now so the AMD display driver changes take effect. Save your work first.",
                ConfirmText: "Restart now", CancelText: "Not now", DefaultCancel: true), Window.GetWindow(this))) return;

        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "shutdown.exe",
                Arguments = "/r /t 0",
                UseShellExecute = false,
                CreateNoWindow = true
            });
        }
        catch (Exception ex)
        {
            AmdStatusText.Text = $"Could not start reboot: {ex.Message}";
            AmdStatusText.SetResourceReference(TextBlock.ForegroundProperty, "IslandNegativeBrush");
        }
    }

    private void OledCare_Click(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || Loading || ViewModel == null) return;
        bool enabled = OledCareCheck.IsChecked == true;
        OledDimRow.IsEnabled = enabled;
        ViewModel.UpdateSettings(x => x.OledCareEnabled = enabled, SettingsApply.OledCare);
    }

    private void OledDim_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || Loading || ViewModel == null) return;
        if (OledDimCombo.SelectedItem is ComboBoxItem { Tag: int minutes } && minutes != ViewModel.Settings.OledDimAfterMinutes)
            ViewModel.UpdateSettings(x => x.OledDimAfterMinutes = minutes, SettingsApply.OledCare);
    }
}
