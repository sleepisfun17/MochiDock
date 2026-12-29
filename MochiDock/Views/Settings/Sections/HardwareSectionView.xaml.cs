using System.Windows;
using System.Windows.Controls;
using MochiDock.Core;
using MochiDock.ViewModels;
using UserControl = System.Windows.Controls.UserControl;

namespace MochiDock.Views.Settings.Sections;

/// <summary>Hardware alert thresholds. Alerts and the battery module bind to the view model; thresholds write through <see cref="MainViewModel.UpdateSettings"/>.</summary>
public partial class HardwareSectionView : SettingsSectionBase
{
    private bool _syncingTempColors;

    public HardwareSectionView()
    {
        InitializeComponent();
        foreach (int gb in LowDisk.LimitsGb) LowDiskCombo.Items.Add(new ComboBoxItem { Content = $"{gb} GB", Tag = gb });
        Loaded += (s, e) => FillComponentKinds();
    }

    protected override void LoadFromSettings()
    {
        var vm = ViewModel;
        if (vm == null) return;
        {
            if (!CpuSlider.IsMouseCaptureWithin) CpuSlider.Value = vm.Settings.CpuAlertThreshold;
            if (!GpuSlider.IsMouseCaptureWithin) GpuSlider.Value = vm.Settings.GpuAlertThreshold;
            if (!HeatSlider.IsMouseCaptureWithin) HeatSlider.Value = Math.Clamp(vm.Settings.SustainedHeatThreshold, 60, 95);
            LowDiskCombo.SelectedItem = LowDiskCombo.Items.OfType<ComboBoxItem>().First(i => (int)i.Tag == vm.LowDiskLimitGb);
            int minutes = vm.Settings.SustainedHeatMinutes;
            HeatMinutesCombo.SelectedItem = HeatMinutesCombo.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == minutes.ToString(System.Globalization.CultureInfo.InvariantCulture))
                                            ?? HeatMinutesCombo.Items[1];
            var (cpuWarm, cpuHot) = SettingsValidation.NormalizeTempColorPair(
                vm.Settings.CpuTempWarmThreshold, vm.Settings.CpuTempHotThreshold,
                SettingsValidation.DefaultCpuTempWarm, SettingsValidation.DefaultCpuTempHot);
            var (gpuWarm, gpuHot) = SettingsValidation.NormalizeTempColorPair(
                vm.Settings.GpuTempWarmThreshold, vm.Settings.GpuTempHotThreshold,
                SettingsValidation.DefaultGpuTempWarm, SettingsValidation.DefaultGpuTempHot);
            _syncingTempColors = true;
            try
            {
                if (!CpuWarmSlider.IsMouseCaptureWithin) CpuWarmSlider.Value = cpuWarm;
                if (!CpuHotSlider.IsMouseCaptureWithin) CpuHotSlider.Value = cpuHot;
                if (!GpuWarmSlider.IsMouseCaptureWithin) GpuWarmSlider.Value = gpuWarm;
                if (!GpuHotSlider.IsMouseCaptureWithin) GpuHotSlider.Value = gpuHot;
            }
            finally { _syncingTempColors = false; }
            UpdatePawnIoStatus();
            var unit = TaskbarStyle.ParseNetworkUnit(vm.Taskbar.NetworkUnit);
            UnitBytesRadio.IsChecked = unit == TaskbarNetworkUnit.Bytes;
            UnitBitsRadio.IsChecked = unit == TaskbarNetworkUnit.Bits;
            string perfTag = vm.PerformanceMode.ToString();
            PerformanceModeCombo.SelectedItem = PerformanceModeCombo.Items.OfType<ComboBoxItem>()
                .FirstOrDefault(i => string.Equals(i.Tag as string, perfTag, StringComparison.OrdinalIgnoreCase))
                ?? PerformanceModeCombo.Items[0];
        }
    }

    private void PerformanceMode_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || Loading || ViewModel == null) return;
        if (PerformanceModeCombo.SelectedItem is ComboBoxItem { Tag: string tag })
            ViewModel.PerformanceMode = PerformancePolicy.ParseMode(tag);
    }

    private void NetUnit_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || Loading || ViewModel == null) return;
        ViewModel.Taskbar.NetworkUnit = UnitBitsRadio.IsChecked == true ? "Bits" : "Bytes";
    }


    private void UpdatePawnIoStatus()
    {
        bool installed = MochiDock.Services.SensorService.IsPawnIoInstalled;
        PawnIoStatusText.Text = installed
            ? "Installed. Real CPU temperature is available after MochiDock restarts."
            : "Not installed. CPU temperature is an estimate.";
        PawnIoSiteButton.Visibility = PawnIoCopyButton.Visibility = installed ? Visibility.Collapsed : Visibility.Visible;
    }

    private void PawnIoSite_Click(object sender, RoutedEventArgs e)
    {
        MochiDock.Services.ShellLauncher.OpenUri(MochiDock.Services.SensorService.PawnIoUrl);
    }

    private void PawnIoCopy_Click(object sender, RoutedEventArgs e)
    {
        try { System.Windows.Clipboard.SetText(MochiDock.Services.SensorService.PawnIoWingetCommand); PawnIoStatusText.Text = "Copied. Paste it into a terminal, then restart MochiDock."; }
        catch (Exception ex) { MochiDock.Services.AppLog.Warn("Sensors", ex); }
    }

    private void PawnIoCheck_Click(object sender, RoutedEventArgs e) => UpdatePawnIoStatus();

    private void DetectComponents_Click(object sender, RoutedEventArgs e) => MochiDock.Services.UiAsync.Fire(async () =>
    {
        if (ViewModel is { } vm) await vm.DetectPowerComponentsAsync();
    }, "HardwareSection");

    private void ResetComponents_Click(object sender, RoutedEventArgs e) => ViewModel?.ResetPowerComponents();

    private void RemoveComponent_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: PowerComponentItem item }) ViewModel?.RemovePowerComponent(item);
    }

    // Enter commits a number box (the binding updates on LostFocus), the same as tabbing out of it.
    private void ComponentBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter || sender is not System.Windows.Controls.TextBox box) return;
        box.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)?.UpdateSource();
        e.Handled = true;
    }

    private void ComponentName_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter) return;
        AddComponent_Click(sender, e);
        e.Handled = true;
    }

    private void AddComponent_Click(object sender, RoutedEventArgs e)
    {
        var kind = ComponentKindCombo.SelectedItem is ComboBoxItem { Tag: PowerComponentKind chosen } ? chosen : PowerComponentKind.Other;
        ViewModel?.AddPowerComponent(kind, ComponentNameBox.Text);
        ComponentNameBox.Clear();
    }

    private void FillComponentKinds()
    {
        if (ComponentKindCombo.Items.Count > 0) return;
        // Detected kinds (board, memory, drives) are listed too: a second NVMe drive the scan missed can be added by hand.
        foreach (var kind in Enum.GetValues<PowerComponentKind>().Where(k => k != PowerComponentKind.Motherboard))
            ComponentKindCombo.Items.Add(new ComboBoxItem { Content = $"{PowerComponentDefaults.Label(kind)} · ~{PowerComponentDefaults.Watts(kind):0.#} W", Tag = kind });
        ComponentKindCombo.SelectedIndex = 0;
    }

    private void Heat_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || Loading) return;
        double heat = Math.Round(Math.Clamp(HeatSlider.Value, 60, 95));
        int minutes = int.TryParse((HeatMinutesCombo.SelectedItem as ComboBoxItem)?.Tag as string, out int m) ? m : 10;
        ViewModel?.UpdateSettings(x => { x.SustainedHeatThreshold = heat; x.SustainedHeatMinutes = minutes; });
    }

    private void LowDisk_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded && !Loading && LowDiskCombo.SelectedItem is ComboBoxItem { Tag: int gb }) ViewModel?.SetLowDiskLimit(gb);
    }

    private void ClearHistory_Click(object sender, RoutedEventArgs e)
    {
        ViewModel?.StatsHistory?.Clear();
        HistoryRow.Validation = "History cleared.";
    }

    private void Threshold_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsLoaded || Loading) return;
        double cpu = SettingsValidation.ClampCpuGpuThreshold(CpuSlider.Value);
        double gpu = SettingsValidation.ClampCpuGpuThreshold(GpuSlider.Value);
        ViewModel?.UpdateSettings(x => { x.CpuAlertThreshold = cpu; x.GpuAlertThreshold = gpu; }, SettingsApply.HardwareAlerts);
    }

    private void TempColor_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsLoaded || Loading || _syncingTempColors) return;
        double cpuWarm = Math.Round(SettingsValidation.ClampTempColorThreshold(CpuWarmSlider.Value, SettingsValidation.DefaultCpuTempWarm));
        double cpuHot = Math.Round(SettingsValidation.ClampTempColorThreshold(CpuHotSlider.Value, SettingsValidation.DefaultCpuTempHot));
        double gpuWarm = Math.Round(SettingsValidation.ClampTempColorThreshold(GpuWarmSlider.Value, SettingsValidation.DefaultGpuTempWarm));
        double gpuHot = Math.Round(SettingsValidation.ClampTempColorThreshold(GpuHotSlider.Value, SettingsValidation.DefaultGpuTempHot));
        _syncingTempColors = true;
        try
        {
            if (ReferenceEquals(sender, CpuWarmSlider) && cpuWarm > cpuHot) { cpuHot = cpuWarm; CpuHotSlider.Value = cpuHot; }
            else if (ReferenceEquals(sender, CpuHotSlider) && cpuHot < cpuWarm) { cpuWarm = cpuHot; CpuWarmSlider.Value = cpuWarm; }
            if (ReferenceEquals(sender, GpuWarmSlider) && gpuWarm > gpuHot) { gpuHot = gpuWarm; GpuHotSlider.Value = gpuHot; }
            else if (ReferenceEquals(sender, GpuHotSlider) && gpuHot < gpuWarm) { gpuWarm = gpuHot; GpuWarmSlider.Value = gpuWarm; }
        }
        finally { _syncingTempColors = false; }
        ViewModel?.UpdateSettings(x =>
        {
            x.TempThresholdsMigrated = true;
            x.CpuTempWarmThreshold = cpuWarm;
            x.CpuTempHotThreshold = cpuHot;
            x.GpuTempWarmThreshold = gpuWarm;
            x.GpuTempHotThreshold = gpuHot;
        }, SettingsApply.CapsuleRefresh | SettingsApply.HardwareAlerts);
    }
}
