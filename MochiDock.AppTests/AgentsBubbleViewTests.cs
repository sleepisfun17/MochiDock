using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using MochiDock.Controls;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;
using MochiDock.ViewModels;
using MochiDock.Views;

namespace MochiDock.AppTests;

/// <summary>The agents in the capsule, their session list, and how they and the "needs you" notice share the work.</summary>
[Collection(WpfCollection.Name)]
public sealed class AgentsBubbleViewTests(WpfFixture wpf)
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    private static MainViewModel Model(string style = "Bubble")
    {
        var model = (MainViewModel)RuntimeHelpers.GetUninitializedObject(typeof(MainViewModel));
        void Set(string field, object value) => typeof(MainViewModel).GetField(field, Private)!.SetValue(model, value);
        Set("_settings", new AppSettings { EnablePrayerTimes = false, EnableDesktopCompanion = false, QuietHoursEnabled = false, EnableHardwareAlerts = true, EnableAiUsageAlerts = true, AgentIndicatorStyle = style });
        Set("_displayAwake", true);
        Set("_currentMedia", new MediaInfo());
        Set("_notificationQueue", new List<IslandCardType>());
        Set("_hardwareNoticeTimer", new DispatcherTimer());
        Set("_agentNews", new List<AiAgentTransition>());
        Set("<Updates>k__BackingField", new UpdatesViewModel(model));
        return model;
    }

    private static AiAgentSession Session(string provider, string name, AiAgentState state, double minutes, string project = "", string title = "") =>
        new(provider + minutes, provider, name, project, "", state, DateTimeOffset.UtcNow.AddMinutes(-minutes)) { Title = title };

    private static AiAgentSession[] Mixed() =>
    [
        Session("codex", "Codex", AiAgentState.Working, 3, "miruku-playbook", "Tidy the notes"),
        Session("claude", "Claude Code", AiAgentState.WaitingForInput, 12, "MochiDock", "Turn the agent dot into a bubble that lists every session"),
        Session("antigravity", "Antigravity", AiAgentState.Working, 45),
    ];

    private static void Agents(MainViewModel model, params AiAgentSession[] sessions) =>
        typeof(MainViewModel).GetMethod("ShowAgentSessions", Private)!.Invoke(model, [sessions]);

    private static void Tell(MainViewModel model, AiAgentTransitionKind kind, AiAgentSession session) =>
        typeof(MainViewModel).GetMethod("ShowAgentNews", Private)!.Invoke(model, [new[] { new AiAgentTransition(kind, session, TimeSpan.FromMinutes(2)) }]);

    private static void Layout(FrameworkElement element, double width)
    {
        element.Measure(new Size(width, double.PositiveInfinity));
        element.Arrange(new Rect(element.DesiredSize));
        element.Dispatcher.Invoke(() => { }, DispatcherPriority.Loaded);
        element.UpdateLayout();
    }

    [Fact]
    public void TheCapsuleShowsLogosAndWordsApart() => wpf.Run(() =>
    {
        AppResources.Load();
        ThemeService.ApplyTheme(new Window(), ThemePolicy.Default);
        var logos = new AgentsCapsuleReadout();
        var words = new AgentsCapsuleReadout();
        Visibility Part(AgentsCapsuleReadout readout, string name) => ((UIElement)readout.FindName(name)).Visibility;

        Assert.Equal(AgentIconStack.IconSize, logos.ShowLogos(AgentsBubble.Build([Mixed()[0]]), words: false));
        Assert.Equal((Visibility.Collapsed, Visibility.Collapsed), (Part(logos, "Label"), Part(logos, "AttentionDot")));

        // More agents without a layout pass in between: the width follows.
        Assert.Equal(AgentIconStack.WidthOf(2), logos.ShowLogos(AgentsBubble.Build([Mixed()[0], Mixed()[2]]), words: false));

        var asks = AgentsBubble.Build(Mixed());
        Assert.Equal(AgentIconStack.IconSize, logos.ShowLogos(asks, words: true));   // only the one that asks
        Assert.Equal(Visibility.Collapsed, Part(logos, "AttentionDot"));
        Assert.True(logos.ShowLogos(asks, words: false) > AgentIconStack.WidthOf(3));
        Assert.Equal(Visibility.Visible, Part(logos, "AttentionDot"));

        double width = words.ShowWords(asks, "needs you");
        Assert.Equal("needs you", ((TextBlock)words.FindName("Label")).Text);
        Layout(words, 300);
        Assert.InRange(words.ActualWidth - width - AgentsCapsuleReadout.HitPadding * 2, -1.5, 1.5);

        // What an agent does: every word gets the same width.
        var works = AgentsBubble.Build([Mixed()[0]]);
        Assert.Single(AiAgentSteps.Words.Append("2 working").Select(w => words.ShowWords(works, w)).Distinct());
        Assert.Equal(AgentIconStack.IconSize, logos.ShowLogos(works, words: true));
        Assert.Equal(width, words.ShowWords(asks, "needs you"));   // and gives it back
    });

    [Fact]
    public void WhatTheAgentDoesTakesTheWeathersPlace_ButNotAPrayers() => wpf.Run(() =>
    {
        var model = Model();
        model.Settings.ShowWeatherInCapsule = true;
        typeof(MainViewModel).GetField("_weatherInfo", Private)!.SetValue(model, new WeatherInfo());
        var edits = Mixed()[0] with { Step = AiAgentStep.Editing };
        Agents(model, edits);
        Assert.Equal("Editing", model.AgentCapsuleWords);
        Assert.False(model.IsWeatherInMainPill);
        Assert.True(model.IsRestingClockPill);
        Agents(model, edits with { Step = AiAgentStep.Running });
        Assert.Equal("Editing", model.AgentCapsuleWords);   // each word stays for a moment
        Agents(model, edits, Mixed()[2]);
        Assert.Equal("2 working", model.AgentCapsuleWords);
        model.Settings.ShowAgentStatusInCapsule = false;
        Assert.Equal("", model.AgentCapsuleWords);
        Assert.True(model.IsWeatherInMainPill);

        model.Settings.ShowAgentStatusInCapsule = true;
        typeof(MainViewModel).GetField("_currentPrayerSchedule", Private)!.SetValue(model, new PrayerSchedule { NextPrayer = new PrayerTimeItem() });
        Assert.False(model.IsPrayerBesideClock);   // the weather's place is not free for the prayer badge
        model.Settings.ShowWeatherInCapsule = false;
        Assert.True(model.IsPrayerBesideClock);
        Assert.False(model.IsRestingClockPill);    // so the logo shows without words
        Agents(model);
        Assert.Equal("", model.AgentCapsuleWords);
    });

    [Fact]
    public void ANewStepKeepsTheRowsOfTheList() => wpf.Run(() =>
    {
        AppResources.Load();
        var list = new AgentSessionsView();
        list.ShowSessions(Mixed());
        var rows = Rows(list);
        var next = Mixed();
        next[0] = next[0] with { Step = AiAgentStep.Reading };
        list.ShowSessions(next);
        Assert.Equal(rows, Rows(list));
        Assert.Equal("Reading", rows[0].Badge);
        list.ShowSessions(next[..2]);
        Assert.Equal(2, Rows(list).Count);
    });

    [Fact]
    public void NeedsYouTakesTheWeathersPlaceUntilItIsAnswered() => wpf.Run(() =>
    {
        var model = Model();
        model.Settings.ShowWeatherInCapsule = true;
        typeof(MainViewModel).GetField("_weatherInfo", Private)!.SetValue(model, new WeatherInfo());
        Assert.True(model.IsWeatherInMainPill);
        model.Settings.ShowAgentStatusInCapsule = false;
        Agents(model, Mixed()[0]);
        Assert.True(model.IsWeatherInMainPill);
        Agents(model, Mixed());
        Assert.False(model.IsWeatherInMainPill);
        Assert.True(model.IsRestingClockPill);
        model.DismissAgentSession(Mixed()[1] with { SinceUtc = model.AgentSessions[0].SinceUtc });
        Assert.True(model.IsWeatherInMainPill);
    });

    [Theory]
    [InlineData(ThemePolicy.Default)]
    [InlineData(ThemePolicy.Matcha)]
    public void TheListShowsEverySessionAndDismissesOne(string theme) => wpf.Run(() =>
    {
        AppResources.Load();
        ThemeService.ApplyTheme(new Window(), theme);
        var model = Model();
        Agents(model, Mixed());
        var list = new AgentSessionsView { DataContext = model };
        var window = new Window { Left = -20000, Top = -20000, Width = 330, Height = 260, ShowActivated = false, ShowInTaskbar = false, WindowStyle = WindowStyle.None, Content = list };
        window.SetResourceReference(Control.BackgroundProperty, "IslandSurfaceBrush");
        try
        {
            window.Show();
            Layout(list, 314);
            Assert.Equal(["Claude Code", "Antigravity", "Codex"], Rows(list).Select(r => r.Name));
            Assert.Equal(["Needs input", "Working", "Working"], Rows(list).Select(r => r.Badge));
            Assert.Equal(["12 min", "45 min", "3 min"], Rows(list).Select(r => r.Elapsed));
            Assert.Equal([true, true, false], Rows(list).Select(r => r.CanDismiss));
            CardPicture.Save(list, list.ActualWidth, list.ActualHeight, "agent-sessions-" + theme);

            Buttons(list, "DismissButton")[0].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Equal(["Antigravity", "Codex"], Rows(list).Select(r => r.Name));
            Assert.Equal("2 working", model.AgentsBubbleState.Label);

            Agents(model);
            Assert.Equal(Visibility.Collapsed, list.Visibility);
            Assert.False(model.IsAgentsBubbleVisible);
        }
        finally { window.Close(); }
    });

    private static List<AgentSessionRow> Rows(AgentSessionsView view) => ((ItemsControl)view.FindName("Rows")).Items.Cast<AgentSessionRow>().ToList();

    private static List<Button> Buttons(DependencyObject root, string name) => CardPicture.Descendants(root).OfType<Button>().Where(b => b.Name == name).ToList();

    [Fact]
    public void TheBubbleReplacesOnlyTheNeedsYouNotice() => wpf.Run(() =>
    {
        var asks = Mixed()[1];
        var bubble = Model();
        Agents(bubble, asks);
        Tell(bubble, AiAgentTransitionKind.NeedsInput, asks);
        Assert.True(bubble.IsAgentsBubbleVisible);
        Assert.False(bubble.IsHardwareNoticeVisible);
        Tell(bubble, AiAgentTransitionKind.Finished, Mixed()[0]);
        Assert.Equal("Codex finished", bubble.HardwareNoticeTitle);
        Assert.True(bubble.IsHardwareNoticeVisible);

        foreach (string style in new[] { "Dot", "Off" })
        {
            var other = Model(style);
            Agents(other, asks);
            Tell(other, AiAgentTransitionKind.NeedsInput, asks);
            Assert.False(other.IsAgentsBubbleVisible);
            Assert.Equal("Claude Code needs you", other.HardwareNoticeTitle);
        }
    });

    [Fact]
    public void TheDotIsOnlyForItsOwnStyle() => wpf.Run(() =>
    {
        foreach (var (style, dot) in new[] { ("Off", false), ("Dot", true), ("Bubble", false) })
        {
            var model = Model(style);
            typeof(MainViewModel).GetField("_anyAgentWorking", Private)!.SetValue(model, true);
            Assert.Equal(dot, model.IsAiAgentWorking);
        }
    });

    [Fact]
    public void ThePulseRunsOnlyWhileWorkingAndSeen() => wpf.Run(() =>
    {
        if (!SystemParameters.ClientAreaAnimation) return;
        AppResources.Load();
        var icons = new AgentIconStack { ProviderIds = ["claude"], IsPulsing = true };
        var window = new Window { Left = -20000, Top = -20000, Width = 100, Height = 60, ShowActivated = false, ShowInTaskbar = false, WindowStyle = WindowStyle.None, Content = icons };
        try
        {
            window.Show();
            Assert.True(icons.HasAnimatedProperties);
            MotionPause.SetLocked(true);
            Assert.False(icons.HasAnimatedProperties);
            MotionPause.SetLocked(false);
            Assert.True(icons.HasAnimatedProperties);
            icons.IsPulsing = false;
            Assert.False(icons.HasAnimatedProperties);
        }
        finally { MotionPause.SetLocked(false); window.Close(); }
    });
}
