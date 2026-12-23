using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using MochiDock.Controls;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;
using MochiDock.ViewModels;

namespace MochiDock.AppTests;

/// <summary>The two-line capsule notice: icon, title, detail, progress, and the agent notices that join each other.</summary>
[Collection(WpfCollection.Name)]
public sealed class CapsuleNoticeViewTests(WpfFixture wpf)
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    private static MainViewModel Model()
    {
        var model = (MainViewModel)RuntimeHelpers.GetUninitializedObject(typeof(MainViewModel));
        void Set(string field, object value) => typeof(MainViewModel).GetField(field, Private)!.SetValue(model, value);
        Set("_settings", new AppSettings { EnablePrayerTimes = false, EnableDesktopCompanion = false, QuietHoursEnabled = false, EnableHardwareAlerts = true, EnableAiUsageAlerts = true });
        Set("_displayAwake", true);
        Set("_currentMedia", new MediaInfo());
        Set("_notificationQueue", new List<IslandCardType>());
        Set("_hardwareNoticeTimer", new DispatcherTimer());
        Set("_agentNews", new List<AiAgentTransition>());
        Set("<Updates>k__BackingField", new UpdatesViewModel(model));
        return model;
    }

    private static void Show(MainViewModel model, CapsuleNoticeKind kind, string title, string detail, NoticeTone? tone = null, double? progress = null, string provider = "")
    {
        typeof(MainViewModel).GetMethod("ShowTwoLineNotice", Private)!.Invoke(model, [kind, title, detail, 60, tone, progress, provider, null]);
        ((DispatcherTimer)typeof(MainViewModel).GetField("_hardwareNoticeTimer", Private)!.GetValue(model)!).Stop();
        typeof(MainViewModel).GetMethod("NotifyHardwareNotice", Private)!.Invoke(model, [false]);
    }

    private static void ShowAgents(MainViewModel model, params AiAgentTransition[] transitions) =>
        typeof(MainViewModel).GetMethod("ShowAgentNews", Private)!.Invoke(model, [transitions]);

    private static AiAgentTransition Agent(AiAgentTransitionKind kind, string id, string project) =>
        new(kind, new AiAgentSession(id, "claude", "Claude Code", project, "", AiAgentState.Idle, DateTimeOffset.UtcNow) { Title = "Chat " + id }, TimeSpan.FromMinutes(12));

    [Theory]
    [InlineData(ThemePolicy.Default)]
    [InlineData(ThemePolicy.Matcha)]
    public void EveryKindDrawsAnIconAndTwoLinesThatFit(string theme) => wpf.Run(() =>
    {
        AppResources.Load();
        ThemeService.ApplyTheme(new Window(), theme);
        var rows = new StackPanel();
        rows.SetResourceReference(Panel.BackgroundProperty, "IslandGroundBrush");
        System.Windows.Documents.TextElement.SetFontFamily(rows, (System.Windows.Media.FontFamily)Application.Current.FindResource("IslandUiFont"));
        var views = new List<CapsuleNoticeReadout>();
        void Add(CapsuleNoticeKind kind, string title, string detail, NoticeTone? tone = null, double? progress = null, string provider = "")
        {
            var model = Model();
            Show(model, kind, title, detail, tone, progress, provider);
            Assert.True(model.IsHardwareNoticeVisible, kind.ToString());
            var view = new CapsuleNoticeReadout { DataContext = model, Height = 48, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(12, 0, 12, 0) };
            views.Add(view);
            rows.Children.Add(view);
        }
        Add(CapsuleNoticeKind.AiUsage, "Claude Code finished", "MochiDock · worked 12 min", NoticeTone.Good, provider: "claude");
        Add(CapsuleNoticeKind.AiUsage, "Codex needs you", "MochiDock · waiting for your answer", NoticeTone.Attention, provider: "codex");
        Add(CapsuleNoticeKind.Download, "Downloading video", "64% · 2.10MiB/s · ETA 00:12", progress: 0.64);
        foreach (var kind in Enum.GetValues<CapsuleNoticeKind>().Where(k => k != CapsuleNoticeKind.None))
            Add(kind, kind + " title", "The smaller line under it");

        rows.Dispatcher.Invoke(() => { }, DispatcherPriority.Loaded);
        for (int pass = 0; pass < 2; pass++)
        {
            foreach (var view in views) view.Width = view.MeasureCapsuleWidth() - 62;   // what the capsule leaves for it
            rows.InvalidateMeasure();
            rows.Measure(new Size(360, double.PositiveInfinity));
            rows.Arrange(new Rect(rows.DesiredSize));
            rows.UpdateLayout();
        }
        foreach (var view in views)
        {
            var button = (Button)view.FindName("CapsuleNoticeButton");
            Assert.InRange(((FrameworkElement)button.Content).ActualHeight, 25, 46);
            Assert.NotNull(((NoticeIcon)view.FindName("NoticeMark")).Brush);
            foreach (string name in new[] { "NoticeLabel", "NoticeDetailLabel" })
            {
                var label = (TextBlock)view.FindName(name);
                double cut = label.ActualWidth;
                label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Assert.True(label.DesiredSize.Width <= cut + 1, $"{label.Text} is cut");
            }
        }
        CardPicture.Save(rows, rows.ActualWidth, rows.ActualHeight, "capsule-notices-" + theme);
    });

    [Fact]
    public void AgentsThatEndCloseTogetherShareOneNotice_AndAnAnsweredQuestionEndsIt() => wpf.Run(() =>
    {
        var model = Model();
        ShowAgents(model, Agent(AiAgentTransitionKind.Finished, "a", "One"));
        Assert.Equal(("Claude Code finished", "One · worked 12 min"), (model.HardwareNoticeTitle, model.HardwareNoticeDetail));
        Assert.StartsWith("Chat a", model.HardwareNoticeToolTip);
        ShowAgents(model, Agent(AiAgentTransitionKind.Finished, "b", "Two"));
        Assert.Equal(("2 agents finished", "One, Two"), (model.HardwareNoticeTitle, model.HardwareNoticeDetail));

        // Another notice in between starts afresh.
        Show(model, CapsuleNoticeKind.LowDisk, "Drive C: is almost full", "8.2 GB free");
        ShowAgents(model, Agent(AiAgentTransitionKind.NeedsInput, "c", "Three"));
        Assert.Equal("Claude Code needs you", model.HardwareNoticeTitle);

        typeof(MainViewModel).GetMethod("DropAnsweredAgentNotice", Private)!.Invoke(model, [Array.Empty<AiAgentSession>()]);
        Assert.False(model.IsHardwareNoticeVisible);
    });
}
