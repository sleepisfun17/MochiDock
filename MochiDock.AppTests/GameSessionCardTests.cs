using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Threading;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;
using MochiDock.ViewModels;

namespace MochiDock.AppTests;

/// <summary>When the card after a game shows and goes away again. The model has no running services and no sound.</summary>
[Collection(WpfCollection.Name)]
public sealed class GameSessionCardTests(WpfFixture wpf)
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly TimeSpan None = TimeSpan.Zero, Later = TimeSpan.FromSeconds(6);

    private static void Set(MainViewModel model, string field, object? value) => typeof(MainViewModel).GetField(field, Private)!.SetValue(model, value);

    private void Run(Action<MainViewModel> test) => wpf.Run(() =>
    {
        bool sound = SoundService.Enabled;
        SoundService.Enabled = false;
        try
        {
            AppResources.Load();
            var model = (MainViewModel)RuntimeHelpers.GetUninitializedObject(typeof(MainViewModel));
            Set(model, "_settings", new AppSettings { EnableDesktopCompanion = false });
            Set(model, "_displayAwake", true);
            Set(model, "_currentMedia", new MediaInfo());
            Set(model, "_notificationQueue", new List<IslandCardType>());
            Set(model, "_autoCollapseTimer", new DispatcherTimer());
            Set(model, "_queuedGamingPreviews", Activator.CreateInstance(typeof(MainViewModel).GetField("_queuedGamingPreviews", Private)!.FieldType));
            Set(model, "<SummaryLines>k__BackingField", new System.Collections.ObjectModel.ObservableCollection<SummaryLine>());
            Set(model, "<Updates>k__BackingField", new UpdatesViewModel(model));
            Set(model, "<WhatsApp>k__BackingField", RuntimeHelpers.GetUninitializedObject(typeof(WhatsAppViewModel)));
            Set(model, "<Email>k__BackingField", RuntimeHelpers.GetUninitializedObject(typeof(EmailViewModel)));
            Set(model, "<Discord>k__BackingField", RuntimeHelpers.GetUninitializedObject(typeof(DiscordViewModel)));
            test(model);
        }
        finally { SoundService.Enabled = sound; }
    });

    private static void Finish(MainViewModel model)
    {
        Set(model, "_pendingGameSession", new GameSessionRecord { Game = "game", Seconds = 3600, AverageFps = 120 });
        Set(model, "_pendingGameSessionAt", DateTime.UtcNow);
        Set(model, "_pendingTrendLine", "");
    }

    private static bool CardOpen(MainViewModel model) => model.IsExpanded && model.ActiveCardType == IslandCardType.Summary;

    [Fact]
    public void AltTabShowsNothingAndClosingTheGameShowsTheSummaryOnce() => Run(model =>
    {
        model.UpdateGamingCard(false, changed: true, sessionClosed: false, paused: true, None);
        model.UpdateGamingCard(false, changed: false, sessionClosed: false, paused: true, Later);
        Assert.False(CardOpen(model));

        Finish(model);
        model.UpdateGamingCard(false, changed: false, sessionClosed: true, paused: false, None);
        Assert.True(CardOpen(model));
        Assert.Contains("Game session complete", model.SummaryTitle);

        model.DismissSummary();
        model.UpdateGamingCard(false, changed: false, sessionClosed: false, paused: false, None);
        Assert.False(CardOpen(model));
    });

    [Fact]
    public void AGameInFrontTakesTheCardAway() => Run(model =>
    {
        Finish(model);
        model.UpdateGamingCard(false, changed: true, sessionClosed: true, paused: false, None);
        Assert.True(CardOpen(model));

        model.UpdateGamingCard(true, changed: true, sessionClosed: false, paused: false, None);
        Assert.False(model.IsExpanded);
        Assert.NotEqual(IslandCardType.Summary, model.ActiveCardType);
    });

    [Fact]
    public void HeldMessagesShowAfterAFewSecondsAwayWithoutTheSessionNumbers() => Run(model =>
    {
        Set(model, "_queuedGamingWhatsAppCount", 2);
        model.UpdateGamingCard(false, changed: true, sessionClosed: false, paused: true, None);
        Assert.False(CardOpen(model));

        model.UpdateGamingCard(false, changed: false, sessionClosed: false, paused: true, Later);
        Assert.True(CardOpen(model));
        Assert.Contains("While you were gaming", model.SummaryTitle);
        Assert.Equal("2 WhatsApp messages", model.SummaryDetails);
        Assert.False(model.HasSummaryLines);

        model.UpdateGamingCard(true, changed: true, sessionClosed: false, paused: false, None);
        Assert.False(CardOpen(model));
    });

    [Fact]
    public void AQuickAltTabKeepsTheMessagesForLater() => Run(model =>
    {
        Set(model, "_queuedGamingWhatsAppCount", 1);
        model.UpdateGamingCard(false, changed: true, sessionClosed: false, paused: true, None);
        model.UpdateGamingCard(true, changed: true, sessionClosed: false, paused: false, None);
        Assert.False(CardOpen(model));
        model.UpdateGamingCard(false, changed: true, sessionClosed: false, paused: true, Later);
        Assert.Equal("1 WhatsApp message", model.SummaryDetails);
    });

    [Fact]
    public void ASummaryThatIsNotAboutAGameStays() => Run(model =>
    {
        model.ActiveCardType = IslandCardType.Summary;
        model.IsExpanded = true;
        model.UpdateGamingCard(true, changed: true, sessionClosed: false, paused: false, None);
        Assert.True(CardOpen(model));
    });

    [Fact]
    public void AClosedOrReusedProcessIsNotTheSameGame()
    {
        var me = HardwareMonitorService.IdentifyProcess(Environment.ProcessId);
        Assert.True(HardwareMonitorService.IsSameProcessRunning(me));
        Assert.False(HardwareMonitorService.IsSameProcessRunning(me with { StartTicks = me.StartTicks - 1 }));

        using var other = Process.Start(new ProcessStartInfo("ping.exe", "-n 30 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false })!;
        try
        {
            var game = HardwareMonitorService.IdentifyProcess(other.Id);
            Assert.True(HardwareMonitorService.IsSameProcessRunning(game));
            other.Kill();
            other.WaitForExit();
            Assert.False(HardwareMonitorService.IsSameProcessRunning(game));
        }
        finally { if (!other.HasExited) other.Kill(); }
    }
}
