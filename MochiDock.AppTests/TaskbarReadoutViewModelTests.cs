using System.ComponentModel;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;
using MochiDock.ViewModels;

namespace MochiDock.AppTests;

/// <summary>
/// The taskbar readout view model against a fake host: settings changes go through the host, the sampler runs only while a
/// sampled item is on and the PC is in use, and the blocks follow the host's data. Runs on the WPF thread (DispatcherTimer).
/// </summary>
[Collection(WpfCollection.Name)]
public sealed class TaskbarReadoutViewModelTests(WpfFixture wpf)
{
    internal sealed class FakeHost : ITaskbarReadoutHost
    {
        public AppSettings Settings { get; } = new();
        public int Saves { get; private set; }
        public int Samples => Volatile.Read(ref _samples);
        private int _samples;
        public bool BatteriesHidden { get; private set; }
        public bool Locked { get; set; }
        public WeatherInfo? Weather { get; set; }

        public event PropertyChangedEventHandler? PropertyChanged;
        public event Action<SettingsApply>? SettingsChanged;
        public event Action? DeviceBatteriesChanged;
        public event Action? DeviceBatterySettingsChanged;

        public void UpdateSettings(Action<AppSettings> change, SettingsApply effects = SettingsApply.None)
        {
            change(Settings);
            Saves++;
            SettingsChanged?.Invoke(effects);
        }

        public void RaiseWeatherChanged() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(WeatherInfo)));
        public void RaiseDeviceEvents() { DeviceBatteriesChanged?.Invoke(); DeviceBatterySettingsChanged?.Invoke(); }

        public PrayerSchedule? CurrentPrayerSchedule { get; set; }
        public string NextPrayerLabel { get; set; } = "";
        public WeatherInfo? WeatherInfo => Weather;
        public HardwareStats HardwareStats { get; } = new();
        public bool IsWorkstationLocked => Locked;
        public bool IsDisplayAwake => true;
        public IReadOnlyList<DeviceBatteryReading> TaskbarDeviceBatteries => Array.Empty<DeviceBatteryReading>();
        public string GetDeviceBatteryHistory(string key) => "";
        public void HideDeviceBatteriesOnTaskbar() => BatteriesHidden = true;
        public void ResetTaskbarSampling() { }
        public TaskbarSample SampleTaskbar(TaskbarNeeds needs)
        {
            Interlocked.Increment(ref _samples);
            return new TaskbarSample { CpuPercent = 42 };
        }
        public string DetectedCpuName => "Test CPU";
        public string DetectedGpuName => "Test GPU";
    }

    [Fact]
    public void NothingRunsBeforeStart() => wpf.Run(() =>
    {
        var host = new FakeHost();
        host.Settings.TaskbarShowCpuLoad = true;
        var vm = new TaskbarReadoutViewModel(host);

        vm.ApplySampler();

        Assert.False(vm.IsSampling);
        Assert.Equal(0, host.Samples);
        Assert.Empty(vm.Blocks);
    });

    [Fact]
    public void TurningOnASampledItemSavesAndStartsTheSampler() => wpf.Run(() =>
    {
        var host = new FakeHost();
        var vm = new TaskbarReadoutViewModel(host);
        vm.Start();
        Assert.False(vm.IsSampling);

        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        int blocksChanged = 0;
        vm.BlocksChanged += () => blocksChanged++;

        vm.ShowCpuLoad = true;

        Assert.True(host.Settings.TaskbarShowCpuLoad);
        Assert.Equal(1, host.Saves);
        Assert.Contains(nameof(TaskbarReadoutViewModel.ShowCpuLoad), changed);
        Assert.True(vm.IsSampling);
        // The sample runs on a pool thread and is applied through the dispatcher: pump it until the block shows up.
        for (int i = 0; i < 200 && !vm.Blocks.Any(b => b.Kind == TaskbarBlockKind.System); i++)
        {
            System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
            Thread.Sleep(10);
        }
        Assert.True(host.Samples >= 1);
        Assert.Contains(vm.Blocks, b => b.Kind == TaskbarBlockKind.System);
        Assert.True(blocksChanged >= 1);
        vm.Stop();
    });

    [Fact]
    public void SettingTheSameValueAgainDoesNotSave() => wpf.Run(() =>
    {
        var host = new FakeHost();
        var vm = new TaskbarReadoutViewModel(host);
        vm.Start();

        vm.ShowMemory = false;
        vm.FontBold = host.Settings.TaskbarFontBold;

        Assert.Equal(0, host.Saves);
    });

    [Fact]
    public void TheSamplerPausesWhileLocked() => wpf.Run(() =>
    {
        var host = new FakeHost();
        host.Settings.TaskbarShowCpuLoad = true;
        var vm = new TaskbarReadoutViewModel(host);
        vm.Start();
        Assert.True(vm.IsSampling);

        host.Locked = true;
        vm.ApplySampler();
        Assert.False(vm.IsSampling);

        host.Locked = false;
        vm.ApplySampler();
        Assert.True(vm.IsSampling);
        vm.Stop();
        Assert.False(vm.IsSampling);
    });

    [Theory]
    [InlineData(ThemePolicy.Default)]
    [InlineData(ThemePolicy.Matcha)]
    [InlineData("Penguin")]
    public void TheWeatherCardOfTheTaskbarShowsUvAndAirInTheirColors(string theme) => wpf.Run(() =>
    {
        AppResources.Load();
        ThemeService.ApplyTheme(new System.Windows.Window(), theme);
        var host = new FakeHost();
        var vm = new TaskbarReadoutViewModel(host);
        host.Weather = new WeatherInfo { Temperature = 21, Condition = "Clear", ResolvedCityName = "Jakarta" };
        Assert.DoesNotContain(vm.BuildHoverInfo(TaskbarBlockKind.Weather, [new(TaskbarBlockKind.Weather, "21°", "", false, false, "Weather")])!.Rows, r => r.Label is "UV index" or "Air quality");

        var panel = new System.Windows.Controls.StackPanel { Width = 256, Margin = new System.Windows.Thickness(12) };
        foreach (var (uv, aqi) in new[] { (1, 20), (4, 80), (7, 142), (9, 180), (12, 250) })
        {
            host.Weather = new WeatherInfo { Temperature = 21, Condition = "Clear", ResolvedCityName = "Jakarta", Uv = uv, UvMaxToday = 12, AirQuality = aqi };
            foreach (var row in vm.BuildHoverInfo(TaskbarBlockKind.Weather, [new(TaskbarBlockKind.Weather, "21°", "", false, false, "Weather")])!.Rows.Where(r => r.Label is "UV index" or "Air quality")) panel.Children.Add(MochiDock.Views.TaskbarHoverCardWindow.BuildRowElement(row));
        }
        var frame = new System.Windows.Controls.Border { Child = panel };
        frame.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "IslandSurfaceBrush");
        frame.Measure(new System.Windows.Size(280, 300));
        frame.Arrange(new System.Windows.Rect(0, 0, 280, 300));
        frame.UpdateLayout();
        CardPicture.Save(frame, 280, 300, "taskbar-air-" + theme);
        var values = CardPicture.Descendants(panel).OfType<System.Windows.Controls.TextBlock>().Where(t => t.Text.Length > 0 && char.IsDigit(t.Text[0])).ToList();
        Assert.Equal(10, values.Count);
        Assert.Equal("7 High · max 12", values[4].Text);
        Assert.Equal(5, values.Select(v => v.Foreground.ToString()).Distinct().Count());
    });

    [Fact]
    public void WeatherBlocksFollowTheHostWithoutSampling() => wpf.Run(() =>
    {
        var host = new FakeHost();
        host.Settings.TaskbarShowWeatherTemp = true;
        host.Settings.ShowWeatherTab = true;
        var vm = new TaskbarReadoutViewModel(host);
        vm.Start();
        Assert.DoesNotContain(vm.Blocks, b => b.Kind == TaskbarBlockKind.Weather);

        int blocksChanged = 0;
        vm.BlocksChanged += () => blocksChanged++;
        host.Weather = new WeatherInfo { Temperature = 21, Condition = "Clear" };
        host.RaiseWeatherChanged();

        Assert.Contains(vm.Blocks, b => b.Kind == TaskbarBlockKind.Weather);
        Assert.Equal(1, blocksChanged);
        Assert.False(vm.IsSampling);
        Assert.Equal(0, host.Samples);

        host.RaiseDeviceEvents();   // nothing new to draw: no second change
        Assert.Equal(1, blocksChanged);
    });

    [Fact]
    public void ThePrayerBlockUsesTheHostsNameForTheNextPrayer() => wpf.Run(() =>
    {
        var schedule = new PrayerSchedule { TimeZoneId = "UTC", Date = DateTime.UtcNow.Date };
        schedule.Maghrib.Time = new TimeSpan(23, 59, 59);
        schedule.Isha.Time = new TimeSpan(23, 59, 59);
        schedule.UpdateCountdown();
        var host = new FakeHost { CurrentPrayerSchedule = schedule, NextPrayerLabel = "Iftar" };
        host.Settings.TaskbarPrayerElapsedMinutes = 0;   // the unset prayers are at 00:00 UTC, so just after that one would be "current"
        host.Settings.EnablePrayerTimes = true;
        host.Settings.TaskbarShowPrayer = true;
        var vm = new TaskbarReadoutViewModel(host);
        vm.Start();

        Assert.StartsWith("Next prayer: Iftar", Assert.Single(vm.Blocks, b => b.Kind == TaskbarBlockKind.Prayer).Tooltip);
        vm.Stop();
    });

    [Fact]
    public void HidingABlockTurnsOffAllItsItems() => wpf.Run(() =>
    {
        var host = new FakeHost();
        host.Settings.TaskbarShowCpuLoad = host.Settings.TaskbarShowCpuTemp = host.Settings.TaskbarShowGpuLoad = host.Settings.TaskbarShowGpuTemp = true;
        var vm = new TaskbarReadoutViewModel(host);
        vm.Start();
        int styleChanged = 0;
        vm.StyleChanged += () => styleChanged++;

        vm.HideBlock(TaskbarBlockKind.System);

        Assert.False(vm.ShowCpuLoad || vm.ShowCpuTemp || vm.ShowGpuLoad || vm.ShowGpuTemp);
        Assert.Equal(1, styleChanged);
        Assert.False(vm.IsSampling);
        Assert.DoesNotContain(vm.Blocks, b => b.Kind == TaskbarBlockKind.System);
    });

    [Fact]
    public void HidingTheBatteryBlockGoesThroughTheHost() => wpf.Run(() =>
    {
        var host = new FakeHost();
        var vm = new TaskbarReadoutViewModel(host);
        vm.Start();

        vm.HideBlock(TaskbarBlockKind.Batteries);

        Assert.True(host.BatteriesHidden);
    });

    [Fact]
    public void ReplacedSettingsRefreshEveryBinding() => wpf.Run(() =>
    {
        var host = new FakeHost();
        var vm = new TaskbarReadoutViewModel(host);
        vm.Start();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        int styleChanged = 0;
        vm.StyleChanged += () => styleChanged++;

        vm.OnSettingsReplaced();

        Assert.Contains(string.Empty, changed);   // WPF re-reads every binding
        Assert.Equal(1, styleChanged);
    });

    [Fact]
    public void StyleValuesAreClampedAndNormalized() => wpf.Run(() =>
    {
        var host = new FakeHost();
        var vm = new TaskbarReadoutViewModel(host);
        vm.Start();

        vm.RefreshSeconds = 999;
        vm.Monitor = "  Primary  ";

        Assert.Equal(TaskbarStyle.ClampRefreshSeconds(999), vm.RefreshSeconds);
        Assert.Equal("Primary", host.Settings.TaskbarMonitor);
    });
}
