using MochiDock.Core;

namespace MochiDock.ViewModels;

// The taskbar readout lives in TaskbarReadoutViewModel; this file hosts it (ITaskbarReadoutHost) and keeps the card navigation
// a click on a block starts. Settings, Weather, the prayer schedule, hardware stats and lock state are implemented by the
// existing public members of MainViewModel; the device-battery members are forwarded in MainViewModel.Battery.cs.
public partial class MainViewModel : ITaskbarReadoutHost
{
    /// <summary>The taskbar readout: its settings, sampler and blocks. Created in the constructor, started once settings are loaded.</summary>
    public TaskbarReadoutViewModel Taskbar { get; }

    void ITaskbarReadoutHost.ResetTaskbarSampling() => _hardwareService.ResetTaskbarSampling();
    TaskbarSample ITaskbarReadoutHost.SampleTaskbar(TaskbarNeeds needs) => _hardwareService.SampleTaskbar(needs);
    string ITaskbarReadoutHost.DetectedCpuName => _hardwareService.DetectedCpuName;
    string ITaskbarReadoutHost.DetectedGpuName => _hardwareService.DetectedGpuName;

    /// <summary>A left click on a taskbar block: open the matching card (Stats on the CPU, Memory or Network module, Prayer, Weather, or the Battery page).</summary>
    public void OpenTaskbarBlock(TaskbarBlockKind kind)
    {
        switch (kind)
        {
            case TaskbarBlockKind.System: OpenStatsModule("CPU"); break;
            case TaskbarBlockKind.MemoryDisk: OpenStatsModule("Memory"); break;
            case TaskbarBlockKind.Network: OpenStatsModule("Network"); break;
            case TaskbarBlockKind.Prayer: ShowPrayer(); break;
            case TaskbarBlockKind.Weather: ShowWeather(); break;
            case TaskbarBlockKind.Batteries: OpenBatteryModule(); break;
            case TaskbarBlockKind.AiUsage: NavigateManually(IslandCardType.AiUsage); ShowAiUsage(); break;
        }
    }

    private void ShowAiUsage()
    {
        ActiveCardType = IslandCardType.AiUsage;
        IsExpanded = true;
    }

    private void OpenStatsModule(string module)
    {
        SelectSystemModule(module);
        NavigateManually(IslandCardType.Hardware);
        ShowHardware();
    }
}
