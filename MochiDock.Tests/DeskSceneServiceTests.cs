using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;

namespace MochiDock.Tests;

public class DeskSceneServiceTests
{
    private sealed class Host : IDeskSceneHost
    {
        public List<DeskScene> List { get; } = [];
        public List<string> Calls { get; } = [];
        /// <summary>Calls that report false, and calls that throw, by their first word.</summary>
        public HashSet<string> Refused { get; } = [];
        public HashSet<string> Broken { get; } = [];
        public ManualResetEventSlim? HoldVolume { get; set; }
        public ManualResetEventSlim VolumeStarted { get; } = new();

        public IReadOnlyList<DeskScene> Scenes => List;

        private bool Call(string name, object value)
        {
            lock (Calls) Calls.Add($"{name} {value}");
            if (Broken.Contains(name)) throw new InvalidOperationException("broken");
            return !Refused.Contains(name);
        }

        public bool SetAudioOutput(string deviceId) => Call("audio", deviceId);
        public bool SetMasterVolume(int percent)
        {
            VolumeStarted.Set();
            HoldVolume?.Wait(TimeSpan.FromSeconds(10));
            return Call("volume", percent);
        }
        public bool ApplyBrightnessPreset(string presetName) => Call("brightness", presetName);
        public bool Launch(LaunchTarget target) => Call("launch", target.Name);
        public void SetQuiet(bool quiet) => Call("quiet", quiet);
        public void ApplyTheme(string theme) => Call("theme", theme);
        public void ApplyMascot(string mascot) => Call("mascot", mascot);
        public void StartFocus(int minutes) => Call("focus", minutes);
    }

    private static DeskScene Full() => new()
    {
        Id = "full", Name = "Full", AudioOutputDeviceId = "dev", MasterVolumePercent = 40, MonitorBrightnessPreset = "Day", QuietMode = false,
        ThemeId = "Matcha", MascotId = "Kuro", StartFocusMinutes = 25, LaunchTargets = ["https://example.com", @"C:\App\app.exe --secret"],
    };

    private static (Host Host, DeskSceneService Service) Create(params DeskScene[] scenes)
    {
        var host = new Host();
        host.List.AddRange(scenes);
        return (host, new DeskSceneService(host));
    }

    [Fact]
    public async Task AFullSceneAppliesEverythingTheDeviceBeforeItsVolume()
    {
        var (host, service) = Create(Full());
        var result = await service.ApplySceneAsync("full");
        Assert.Equal(["audio dev", "volume 40", "brightness Day", "quiet False", "theme Matcha", "mascot Kuro", "focus 25", "launch example.com", "launch app.exe"], host.Calls);
        Assert.Equal((9, 0, "Full scene on"), (result!.Applied, result.Failed.Count, result.Notice));
    }

    [Fact]
    public async Task OnlyTheFieldsThatAreSetAreApplied()
    {
        var (host, service) = Create(new DeskScene { Id = "a", Name = "A", MasterVolumePercent = 0, QuietMode = true });
        await service.ApplySceneAsync("a");
        Assert.Equal(["volume 0", "quiet True"], host.Calls);
    }

    [Fact]
    public async Task AMissingAudioDeviceDoesNotStopTheRest()
    {
        var (host, service) = Create(Full());
        host.Refused.Add("audio");
        var result = await service.ApplySceneAsync("full");
        Assert.Equal(9, host.Calls.Count);
        Assert.Equal(["audio output"], result!.Failed);
        Assert.Equal("Full on, but not the audio output", result.Notice);
        Assert.Equal("full", service.ActiveSceneId);
    }

    [Fact]
    public async Task ActionsThatThrowAndLinesThatCannotBeReadOnlyLoseThemselves()
    {
        var scene = Full();
        scene.LaunchTargets.Insert(0, "run.bat");
        var (host, service) = Create(scene);
        host.Broken.UnionWith(["brightness", "theme"]);
        var result = await service.ApplySceneAsync("full");
        Assert.Equal(["brightness", "theme", "launch list"], result!.Failed);
        Assert.Equal(7, result.Applied);
        Assert.Contains("launch app.exe", host.Calls);
        Assert.Equal("Full on, but 3 parts failed", result.Notice);
    }

    [Fact]
    public async Task ASceneThatChangedNothingIsNotActive()
    {
        var (host, service) = Create(new DeskScene { Id = "empty", Name = "Empty" }, new DeskScene { Id = "gone", Name = "Gone", AudioOutputDeviceId = "x" });
        host.Refused.Add("audio");
        Assert.Equal("Empty changes nothing yet", (await service.ApplySceneAsync("empty"))!.Notice);
        Assert.Equal("Gone: nothing could be changed", (await service.ApplySceneAsync("gone"))!.Notice);
        Assert.Null(service.ActiveSceneId);
        Assert.Null(await service.ApplySceneAsync("unknown"));
    }

    [Fact]
    public async Task TheActiveSceneIsAnnouncedOnceAndForgottenWhenDeleted()
    {
        var (host, service) = Create(Full(), new DeskScene { Id = "b", Name = "B", QuietMode = true });
        var seen = new List<string?>();
        service.ActiveSceneChanged += () => seen.Add(service.ActiveSceneId);
        await service.ApplySceneAsync("full");
        await service.ApplySceneAsync("full");
        await service.ApplySceneAsync("b");
        host.List.RemoveAt(0);
        service.OnScenesChanged();
        host.List.Clear();
        service.OnScenesChanged();
        Assert.Equal(["full", "b", null], seen);
    }

    [Fact]
    public async Task ANewerSceneStopsTheOlderAfterTheActionItIsOn()
    {
        var (host, service) = Create(Full(), new DeskScene { Id = "b", Name = "B", QuietMode = true });
        var applied = new List<string>();
        service.Applied += r => applied.Add(r.Name);
        using var hold = host.HoldVolume = new ManualResetEventSlim();
        var first = service.ApplySceneAsync("full");
        Assert.True(host.VolumeStarted.Wait(TimeSpan.FromSeconds(10)));
        Assert.Same(first, service.ApplySceneAsync("full"));   // a second click on the same chip
        var second = service.ApplySceneAsync("b");
        hold.Set();

        Assert.True((await first)!.Cancelled);
        Assert.False((await second)!.Cancelled);
        Assert.Equal(["audio dev", "volume 40", "quiet True"], host.Calls);
        Assert.Equal(["B"], applied);
        Assert.Equal("b", service.ActiveSceneId);
    }

    [Fact]
    public async Task ShutdownStopsARunningSceneAndStartsNoMore()
    {
        var (host, service) = Create(Full());
        using var hold = host.HoldVolume = new ManualResetEventSlim();
        var run = service.ApplySceneAsync("full");
        Assert.True(host.VolumeStarted.Wait(TimeSpan.FromSeconds(10)));
        service.Dispose();
        hold.Set();
        Assert.True((await run)!.Cancelled);
        Assert.Equal(["audio dev", "volume 40"], host.Calls);
        Assert.Null(service.ActiveSceneId);
        Assert.Null(await service.ApplySceneAsync("full"));
    }
}
