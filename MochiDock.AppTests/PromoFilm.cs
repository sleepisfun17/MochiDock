using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MochiDock.Controls;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;
using MochiDock.ViewModels;
using MochiDock.Views;
using MochiDock.Views.Cards;
using static MochiDock.AppTests.PromoStage;

namespace MochiDock.AppTests;

/// <summary>Films the scenes of the promo video. Only with MOCHIDOCK_FILM set to a folder; see promo-film/README.md.</summary>
[Collection(WpfCollection.Name)]
public sealed class PromoFilm(WpfFixture wpf)
{
    private void Film(Action scene) { if (Environment.GetEnvironmentVariable("MOCHIDOCK_FILM") is { Length: > 0 }) wpf.Run(scene); }

    private static AiAgentSession Session(string id, string name, AiAgentState state, AiAgentStep step, double minutes, string project, string title) =>
        new(id, id, name, project, "", state, DateTimeOffset.UtcNow.AddMinutes(-minutes)) { Title = title, Step = step };

    /// <summary>The logos and words in the capsule: MainWindow.AgentsBubble.cs, as tools/verify/verify-agents-capsule.ps1 places them. Returns the capsule's width.</summary>
    private static double Agents(PromoStage s, string clock, params AiAgentSession[] sessions)
    {
        var m = s.Model;
        Set(m, "_agentStepHold", null);
        Call(m, "ShowAgentSessions", [sessions]);
        var marquee = s.Part<MarqueeTextBlock>("CapsuleMarquee");
        marquee.Text = clock;
        var state = m.AgentsBubbleState;
        var logos = s.Part<AgentsCapsuleReadout>("AgentsReadout");
        var words = s.Part<AgentsCapsuleReadout>("AgentsWords");
        double logosWidth = logos.ShowLogos(state, true), wordsWidth = words.ShowWords(state, m.AgentCapsuleWords);
        double text = CapsuleClockWeatherArranger.MeasureTextWidth(marquee, clock);
        var layout = CapsuleAgentsSlot.BesideMochi(text, 22, logosWidth, wordsWidth, CapsuleClockAlignment.EqualEdges, 2.4);
        CapsuleClockWeatherArranger.Apply(layout, s.Part<ColumnDefinition>("PillCol0"), s.Part<ColumnDefinition>("PillCol2"), s.Part<Grid>("PillMascotHost"), s.Part<FrameworkElement>("PillRightAnchors"), s.Part<FrameworkElement>("PillWeatherBadge"), s.Part<Grid>("PillTickerContent"));
        logos.HorizontalAlignment = HorizontalAlignment.Left;
        logos.Margin = new Thickness(layout.Edge + 22 + CapsuleAgentsSlot.Gap - AgentsCapsuleReadout.HitPadding, 0, 0, 0);
        words.Margin = new Thickness(0, 0, layout.Edge - AgentsCapsuleReadout.HitPadding, 0);
        logos.Visibility = words.Visibility = Visibility.Visible;
        logos.Opacity = 1;
        s.Pill.SetResourceReference(Border.BorderBrushProperty, state.Mode == AgentsBubbleMode.NeedsInput ? "IslandWarningBrush" : "IslandBorderBrush");
        return layout.PillWidth;
    }

    // The wide tour films the same scenes on a wider desktop. Dx moves what was placed for the narrow one to its middle.
    private static bool s_wide;
    private static double W => s_wide ? 880 : 660;
    private static double H => s_wide ? 548 : 636;
    private static double Dx => (W - 660) / 2;
    private const double Zoom = 2.5;
    private void Tour(Action scene)
    {
        (s_wide, PromoStage.Calm) = (true, 1.25);
        try { scene(); }
        finally { (s_wide, PromoStage.Calm) = (false, 1); }
    }
    private static PromoStage Stage(string name)
    {
        var stage = new PromoStage((s_wide ? "tour-" : "") + name, W, H, Zoom);
        stage.Desktop.Margin = new Thickness(Dx, 0, 0, 0);
        return stage;
    }
    // The calendar and the tasks follow the real day, so the film takes place today, at 10:24 in Tokyo.
    private static readonly DateTimeOffset Midnight = new(DateTime.SpecifyKind(DateTime.Today, DateTimeKind.Unspecified), TimeSpan.FromHours(9));
    private static readonly DateTimeOffset Now = Midnight.AddHours(10).AddMinutes(24);
    private static readonly string Day = Now.ToString("ddd d MMM", System.Globalization.CultureInfo.InvariantCulture);
    /// <summary>"Gym every Monday 7:00", seen from now.</summary>
    private static readonly string UntilGym = $"in {(((int)DayOfWeek.Monday - (int)Now.DayOfWeek + 6) % 7 + 1) * 24 - 4}h 36m";
    private static AiAgentSession Claude(AiAgentState state, AiAgentStep step) => Session("claude", "Claude Code", state, step, 12, "recipe-app", "Add a shopping list");
    private static AiAgentSession Codex => Session("codex", "Codex", AiAgentState.Working, AiAgentStep.Running, 4, "garden-site", "Speed up the photo page");

    // ---- Made-up windows behind the dock ----

    private static SolidColorBrush Ink(string hex) => new((Color)ColorConverter.ConvertFromString(hex));
    private static TextBlock Line(string text, string color, double size = 12.5, bool code = true) => new() { Text = text, Foreground = Ink(color), FontSize = size, FontFamily = new FontFamily(code ? "Cascadia Mono, Consolas" : "Segoe UI"), Margin = new Thickness(0, 0, 0, 7), TextWrapping = TextWrapping.Wrap };
    private static Border Bar(double width, string color, double height = 9) => new() { Width = width, Height = height, CornerRadius = new CornerRadius(height / 2), Background = Ink(color), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 9) };
    private static Border FakeWindow(PromoStage s, string title, bool dark, double x, double y, double width, double height, params UIElement[] rows)
    {
        var body = new StackPanel { Margin = new Thickness(18, 12, 18, 0) };
        foreach (var row in rows) body.Children.Add(row);
        var bar = new DockPanel { Height = 30 };
        foreach (string glyph in new[] { "✕", "▢", "–" })
        {
            var button = new TextBlock { Text = glyph, FontSize = 10, Width = 30, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = Ink(dark ? "#9094AC" : "#6A6F88") };
            DockPanel.SetDock(button, Dock.Right);
            bar.Children.Add(button);
        }
        bar.Children.Add(new TextBlock { Text = title, FontSize = 12, FontFamily = new FontFamily("Segoe UI"), Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Foreground = Ink(dark ? "#D7DAEA" : "#3C4058") });
        var top = new Border { Child = bar, CornerRadius = new CornerRadius(8, 8, 0, 0), Background = Ink(dark ? "#262838" : "#E7E9F3") };
        DockPanel.SetDock(top, Dock.Top);
        var content = new DockPanel { Children = { top, body } };
        var window = new Border { Width = width, Height = height, CornerRadius = new CornerRadius(9), Background = Ink(dark ? "#1B1C28" : "#FBFBFE"), BorderBrush = Ink(dark ? "#3A3D52" : "#C9CDE0"), BorderThickness = new Thickness(1), Child = content, RenderTransformOrigin = new Point(0.5, 0.6) };
        Canvas.SetLeft(window, x); Canvas.SetTop(window, y);
        s.Desktop.Children.Add(window);
        return window;
    }
    private static Border Article(PromoStage s) => FakeWindow(s, "Weekend hikes near the coast", false, 70, 170, 520, 420,
        Line("Weekend hikes near the coast", "#2C3048", 21, false), Bar(440, "#D9DCEA"), Bar(462, "#D9DCEA"), Bar(300, "#D9DCEA"),
        new Border { Height = 130, CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 8, 0, 16), Background = new LinearGradientBrush(Color.FromRgb(0x9C, 0xC7, 0xD8), Color.FromRgb(0xE9, 0xD3, 0xB0), 90) },
        Bar(455, "#D9DCEA"), Bar(410, "#D9DCEA"), Bar(446, "#D9DCEA"), Bar(220, "#D9DCEA"));
    private static Border Terminal(PromoStage s) => FakeWindow(s, "Claude Code · recipe-app", true, 40, 220, 580, 380,
        Line("› Add a shopping list to the recipe page", "#9FA5C4"), Line("● Added ShoppingList and its tests", "#7FD1A8"), Line("● 24 tests passed", "#7FD1A8"),
        new Border { BorderBrush = Ink("#E8A15C"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(7), Padding = new Thickness(14, 12, 14, 4), Margin = new Thickness(0, 10, 0, 14), Child = new StackPanel { Children = {
            Line("Should the list be sorted by aisle?", "#F1F2F8", 14), Line("› 1. Yes, by aisle", "#F0B27A", 14), Line("  2. No, keep the order of the recipe", "#A9AEC8", 14) } } });

    /// <summary>Shows or hides something in place, as windows do.</summary>
    private static void Appear(PromoStage s, FrameworkElement window, double seconds = 0.2)
    {
        window.Visibility = Visibility.Visible;
        var scale = new ScaleTransform();
        window.RenderTransform = scale;
        s.Play(seconds, p => { window.Opacity = Math.Min(1, p * 1.6); scale.ScaleX = scale.ScaleY = 0.95 + 0.05 * EaseOut(p); });
    }
    private static void SetMood(PromoStage s, MascotMood mood) { s.Part<MascotControl>("PillMascot").Mood = mood; s.Part<MascotControl>("CardMascot").Mood = mood; }
    private static void PillTo(PromoStage s, double width, double seconds = 0.18)
    {
        double from = s.Pill.Width;
        s.Play(seconds, p => s.Pill.Width = from + (width - from) * EaseOut(p));
    }

    // ---- The scenes ----

    [Fact]
    public void Needs() => Film(() =>
    {
        using var s = Stage("needs");
        Article(s);
        if (s_wide)
        {
            s.Pill.Width = Agents(s, "10:24", Claude(AiAgentState.Working, AiAgentStep.Editing), Codex);
            s.Wait(1.2);
        }
        double width = Agents(s, "10:24", Claude(AiAgentState.WaitingForInput, AiAgentStep.Editing), Codex);
        if (!s_wide)   // the first picture of the short is its cover
        {
            s.Pill.Width = width;
            s.Wait(0.2);
        }
        SetMood(s, MascotMood.Alert);
        s.Cue("alert");
        PillTo(s, width);
        s.Wait(2.6);
    });

    [Fact]
    public void Open() => Film(() =>
    {
        using var s = Stage("open");
        Article(s);
        var terminal = Terminal(s);
        terminal.Visibility = Visibility.Hidden;
        s.Pill.Width = Agents(s, "10:24", Claude(AiAgentState.WaitingForInput, AiAgentStep.Editing), Codex);
        SetMood(s, MascotMood.Alert);
        s.Point(430 + Dx, 250);
        s.Wait(0.35);
        var logos = s.Middle(s.Part<AgentsCapsuleReadout>("AgentsReadout"));
        s.Move(logos.X, logos.Y + 3, 0.55);
        s.Wait(0.15);
        var popover = s.Part<Grid>("AgentsPopover");
        popover.Visibility = Visibility.Visible;
        popover.Opacity = 0;
        s.Shoot();
        var content = s.Part<Border>("AgentsPopoverContent");
        double left = Math.Clamp(logos.X - popover.Width / 2, 8, W - popover.Width - 8);
        popover.Margin = new Thickness(left, logos.Y + s.Part<AgentsCapsuleReadout>("AgentsReadout").ActualHeight / 2 + 2, 0, 0);
        s.Part<System.Windows.Shapes.Path>("AgentsPopoverShape").Data = SpeechBubbleGeometry.Build(popover.Width, content.ActualHeight, SpeechBubbleGeometry.DefaultRadius, logos.X - left, tailOnTop: true);
        s.Play(0.16, p => popover.Opacity = EaseOut(p));
        var row = CardPicture.Descendants(popover).OfType<Border>().First(b => b.Name == "Chrome");
        s.Wait(0.35);
        var at = s.Middle(row);
        bool on = false;
        s.Move(at.X - 40, at.Y + 4, 0.45, (_, y) => { if (!on && y > at.Y - row.ActualHeight / 2) { on = true; row.SetResourceReference(Border.BackgroundProperty, "IslandActionButtonHoverBrush"); } });
        s.Wait(0.3);
        s.Tap();
        row.SetResourceReference(Border.BackgroundProperty, "IslandActionButtonPressedBrush");
        s.Wait(0.1);
        s.Play(0.11, p => popover.Opacity = 1 - p);
        popover.Visibility = Visibility.Collapsed;
        Appear(s, terminal);
        s.Wait(1.7);
    });

    private static FrameworkElement CommandBox(PromoStage s, out Action<string> type)
    {
        var box = new QuickBoxWindow("", "", ThemePolicy.Default, hideFromCapture: false);
        var input = (TextBox)box.FindName("Input");
        var context = new CommandContext(Now.DateTime, true, true, true, new Dictionary<string, decimal> { ["USD/IDR"] = 16000m, ["USD/JPY"] = 160m });
        var content = (FrameworkElement)box.Content;
        box.Content = null;
        content.Width = 588;
        Canvas.SetLeft(content, (660 - 588) / 2 - 14); Canvas.SetTop(content, 206);
        s.Desktop.Children.Add(content);
        type = text =>
        {
            input.Text = text;
            var reading = CommandInput.Read(text, context);
            box.Show(reading.Options.Select(o => new QuickBoxRow(o.Text, o.Action, o)), reading.Hint);
        };
        type("");
        return content;
    }

    [Fact]
    public void Type() => Film(() =>
    {
        using var s = Stage("type");
        Article(s);
        s.Pill.Width = Agents(s, "10:24", Claude(AiAgentState.Working, AiAgentStep.Editing), Codex);
        foreach (string text in new[] { "Dentist tomorrow 10:00", "tea 4 min" })
        {
            var box = CommandBox(s, out var type);
            Appear(s, box, 0.16);
            s.Wait(0.2);
            for (int i = 1; i <= text.Length; i++)
            {
                type(text[..i]);
                if (text[i - 1] != ' ') s.Cue("key");
                s.Wait(text[i - 1] == ' ' ? 0.1 : 0.067);
            }
            s.Wait(1.0);
            s.Cue("enter");
            s.Play(0.12, p => box.Opacity = 1 - p);
            s.Desktop.Children.Remove(box);
            SetMood(s, MascotMood.Happy);
            s.Wait(0.35);
        }
    });

    private static readonly (string Text, string Romaji)[][] Song = new[]
    {
        "改札:kaisatsu ごしに:goshi|ni 雨の:ame|no におい:nioi", "傘は:kasa|wa ひとつで:hitotsu|de 足りる:tariru かな:kana",
        "電車が:densha|ga ひとつ:hitotsu 行きすぎて:ikisugite", "話の:hanashi|no 続き:tsuzuki まだ:mada 途中:tochū", "急がなくても:isoganakute|mo いい:ii からね:kara|ne",
    }.Select(l => l.Split(' ').Select(w => (w.Split(':')[0], w.Split(':')[1].Replace('|', ' '))).ToArray()).ToArray();

    private static void StartSong(PromoStage s)
    {
        var art = new DrawingVisual();
        using (var d = art.RenderOpen())
        {
            d.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x31, 0x45, 0x6B), Color.FromRgb(0x5F, 0x7F, 0xA8), 60), null, new Rect(0, 0, 240, 240));
            d.DrawEllipse(Ink("#F2D06B"), null, new Point(168, 78), 34, 34);
            for (int i = 0; i < 14; i++) d.DrawLine(new Pen(Ink("#66DCE8F8"), 3), new Point(14 + i * 18, 60 + i * 47 % 120), new Point(6 + i * 18, 92 + i * 47 % 120));
        }
        var picture = new System.Windows.Media.Imaging.RenderTargetBitmap(240, 240, 96, 96, PixelFormats.Pbgra32);
        picture.Render(art);
        Set(s.Model, "_currentMedia", new MediaInfo { Title = "雨の改札", Artist = "Kuro (sample)", IsPlaying = true, AlbumArt = picture, Duration = TimeSpan.FromSeconds(214), Position = TimeSpan.FromSeconds(61), CanSeek = true });
        Set(s.Model, "_currentLyrics", new SongLyrics { IsSynced = true, Lines = [new LyricLine { Text = "…" }] });
        Set(s.Model, "_currentAudioDeviceName", "Headphones");
        foreach (string name in new[] { "Current", "Previous", "Next" }) Set(s.Model, $"<{name}LyricPieces>k__BackingField", new System.Collections.ObjectModel.ObservableCollection<RubyPiece>());
    }
    private static void Lyric(PromoStage s, int index)
    {
        string text = string.Concat(Song[index].Select(w => w.Text)), romaji = string.Join(" ", Song[index].Select(w => w.Romaji));
        Set(s.Model, "_currentLyricLine", text);
        Set(s.Model, "_currentLyricRomaji", romaji);
        foreach (var (pieces, line) in new[] { (s.Model.CurrentLyricPieces, index), (s.Model.PreviousLyricPieces, index - 1), (s.Model.NextLyricPieces, index + 1) })
        {
            pieces.Clear();
            if (line >= 0) foreach (var (word, reading) in Song[line]) pieces.Add(new RubyPiece { Text = word, Romaji = reading });
        }
        s.Changed("CurrentMedia", "HasActiveMedia", "HasLyrics", "HasCompactLyricRomaji", "CurrentLyricLine", "CurrentLyricRomaji", "CompactCapsuleText", "IsAudioWaveformVisible", "IsPrimaryCapsuleReading", "CompactCapsuleIconType", "HasCurrentLyricRomaji");
    }
    private static void Tab(PromoStage s, IslandCardType card)
    {
        Set(s.Model, "_activeCardType", card);
        Set(s.Model, "_isExpanded", true);
        s.Changed("ActiveCardType", "IsExpanded", "IsTodayActive", "IsMediaActive", "IsQuickControlsActive", "IsHardwareActive", "IsFileShelfActive");
        s.Header(Day, "10:24");
    }

    [Fact]
    public void Lyrics() => Film(() =>
    {
        using var s = Stage("lyrics");
        Article(s);
        StartSong(s);
        Lyric(s, 0);
        SetMood(s, MascotMood.Music);
        s.Pill.Width = 380;
        s.Point(520 + Dx, 260);
        s.Wait(1.5);
        Lyric(s, 1);
        s.Wait(1.5);
        Lyric(s, 2);
        s.Wait(0.3);
        s.Move(360 + Dx, 26, 0.5);
        s.Tap();
        s.Wait(0.1);
        Tab(s, IslandCardType.Media);
        var card = new MediaCardView { DataContext = s.Model };
        s.ShowCard(card, 620, 234);
        Call(card, "Sync");
        s.ShowCard(card, 620, 234);
        s.Open(620, 234);
        s.Wait(1.2);
        Lyric(s, 3);
        s.ShowCard(card, 620, 234);
        s.Wait(1.7);
    });

    [Fact]
    public void World() => Film(() =>
    {
        using var s = Stage("world");
        Article(s);
        Tab(s, IslandCardType.Today);
        s.Part<StackPanel>("CompactContainer").Visibility = Visibility.Collapsed;
        s.Expanded.Visibility = Visibility.Visible;
        s.Expanded.Width = 620; s.Expanded.Height = 392;
        WorldClockCity[] cities = [new() { City = "Jakarta" }, new() { City = "London" }, new() { City = "New York" }];
        var tokyo = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tokyo");
        var today = new TodayCardView();
        ((FrameworkElement)today.FindName("PageSwitch")).Visibility = Visibility.Visible;
        ((FrameworkElement)today.FindName("CalendarPanel")).Visibility = Visibility.Collapsed;
        ((Button)today.FindName("CalendarPageBtn")).Tag = null;
        ((Button)today.FindName("WorldClockPageBtn")).Tag = "Selected";
        var page = (WorldClockPage)today.FindName("WorldClockPanel");
        page.Visibility = Visibility.Visible;
        void Show(DateTimeOffset? at) { Set(page, "_at", at); page.Show(cities, Now, tokyo); s.ShowCard(today, 620, 392); }
        Show(null);
        var timeline = (Grid)page.FindName("Timeline");
        double left = 104 + 10, bars = timeline.ActualWidth - 104 - 54 - 20;
        Point At(double hour) => s.InCard(timeline, left + bars * hour / 24, timeline.ActualHeight * 0.52);
        var start = At(10.4);
        s.Point(start.X + 60, start.Y + 190);
        s.Wait(1.1);
        s.Move(start.X, start.Y, 0.6);
        s.Tap();
        s.Wait(0.15);
        double shown = -1;
        void Drag(double x)
        {
            double hour = Math.Round((x - At(0).X) / (At(24).X - At(0).X) * 96) / 4;
            if (hour == shown) return;
            shown = hour;
            Show(Midnight.AddHours(hour));
        }
        s.Move(At(21.5).X, start.Y, 2.1, (x, _) => Drag(x));
        s.Cue("enter");
        s.Wait(2.0);
    });

    [Fact]
    public void Desk() => Film(() =>
    {
        using var s = Stage("desk");
        Article(s).Height = 440;
        Tab(s, IslandCardType.QuickControls);
        s.Part<StackPanel>("CompactContainer").Visibility = Visibility.Collapsed;
        s.Expanded.Visibility = Visibility.Visible;
        s.Expanded.Width = 620; s.Expanded.Height = 371;
        foreach (var scene in s.Model.Settings.DeskScenes) scene.Enabled = true;
        // Drawn only: nothing here reads or changes a real switch, level or monitor.
        var card = new QuickControlsCardView();
        Call(card.FindName("Scenes"), "Follow", s.Model);
        void Renew()
        {
            Call(card.FindName("Scenes"), "Follow", (object?)null);
            card = new QuickControlsCardView();
            Call(card.FindName("Scenes"), "Follow", s.Model);
        }
        void Tile(string key, bool on, string text) => card.GetType().GetMethod("ShowTile", Private, [typeof(string), typeof(bool), typeof(bool), typeof(string)])!.Invoke(card, [key, on, true, text]);
        void Levels(double volume, double brightness, bool dark)
        {
            Call(card, "ShowVolume", (float)volume, false);
            Call(card, "ShowDisplays", (object)new[] { new DisplayControlInfo("one", "Desk monitor", false, (int)Math.Round(brightness), 70), new DisplayControlInfo("two", "Side monitor", false, (int)Math.Round(brightness * 0.9), 65) });
            Tile("wifi", true, "On"); Tile("bluetooth", true, "On"); Tile("hotspot", false, "Off"); Tile("mic", false, "Off"); Tile("theme", dark, dark ? "On" : "Off"); Tile("awake", false, "Off"); Tile("musicoff", false, "Off");
            Call(card, "ShowPresets");
            s.ShowCard(card, 620, 371);
        }
        void Choose(string id)
        {
            typeof(DeskSceneService).GetProperty("ActiveSceneId")!.SetValue(s.Model.Scenes, id);
            Call(card.FindName("Scenes"), "Refresh");
        }
        Point Chip(string id) => s.InCard(CardPicture.Descendants((SceneChips)card.FindName("Scenes")).OfType<Button>().First(b => (string)b.Tag == id));
        Levels(45, 60, true);
        s.Point(560 + Dx, 460);
        s.Wait(0.7);
        var coding = Chip("coding");
        s.Move(coding.X, coding.Y, 0.6);
        s.Tap();
        s.Wait(0.08);
        Choose("coding");
        s.Play(0.3, p => Levels(45 - 10 * EaseOut(p), 60 + 25 * EaseOut(p), true));
        Appear(s, FakeWindow(s, "recipe-app · editor", true, 40, 330, 580, 290, [.. Enumerable.Range(0, 5).Select(_ => (UIElement)Line(" ", "#000000", 5)), Line("export function ShoppingList({ items }) {", "#C9B6F2"), Line("  const byAisle = sortByAisle(items);", "#A8C7F0"), Line("  return byAisle.map((aisle) => (", "#A8C7F0"), Line("    <Aisle key={aisle.name} {...aisle} />", "#8FD3B0"), Line("  ));", "#A8C7F0"), Line("}", "#C9B6F2")]));
        s.Wait(1.3);
        var study = Chip("study");
        s.Move(study.X, study.Y, 0.5);
        s.Tap();
        s.Wait(0.08);
        Choose("study");
        s.Theme(ThemePolicy.Matcha);
        Renew();
        SetMood(s, MascotMood.Studying);
        s.Play(0.3, p => Levels(35 - 15 * EaseOut(p), 85 - 40 * EaseOut(p), false));
        Appear(s, FakeWindow(s, "Kanji, week 12", false, 40, 330, 580, 290, [.. Enumerable.Range(0, 5).Select(_ => (UIElement)Line(" ", "#000000", 5)), Line("雨  あめ  rain", "#34402C", 19, false), Line("駅  えき  station", "#34402C", 19, false), Line("傘  かさ  umbrella", "#34402C", 19, false), Line("道  みち  road", "#34402C", 19, false)]));
        s.Wait(1.6);
        Call(card.FindName("Scenes"), "Follow", (object?)null);
    });

    [Fact]
    public void Yours() => Film(() =>
    {
        using var s = Stage("yours");
        StartSong(s);
        Lyric(s, 1);
        Tab(s, IslandCardType.Media);
        s.Part<StackPanel>("CompactContainer").Visibility = Visibility.Collapsed;
        s.Expanded.Visibility = Visibility.Visible;
        s.Expanded.Width = 620; s.Expanded.Height = 234;
        var mascot = new MascotControl { Width = 190, Height = 165, Mood = MascotMood.Music, ShowCornerBadge = false };
        // The body cuts its own shadow off at a square, which shows on a light desktop at this size.
        ((Border)mascot.FindName("MochiBodyBorder")).ClipToBounds = false;
        Canvas.SetLeft(mascot, (660 - 190) / 2); Canvas.SetTop(mascot, s_wide ? 310 : 340);
        s.Desktop.Children.Add(mascot);
        (string Theme, string Mascot)[] looks = [(ThemePolicy.Default, "Mochi"), (ThemePolicy.Matcha, "MatchaMochi"), (ThemePolicy.KuroNight, "Kuro"), (ThemePolicy.Penguin, "PenguinMochi"), (ThemePolicy.Hojicha, "Shiba")];
        for (int i = 0; i < looks.Length; i++)
        {
            MascotControl.CurrentChoice = looks[i].Mascot;
            s.Theme(looks[i].Theme);
            if (i > 0) s.Cue("look");
            var card = new MediaCardView { DataContext = s.Model };
            s.ShowCard(card, 620, 234);
            Call(card, "Sync");
            s.ShowCard(card, 620, 234);
            SetMood(s, MascotMood.Music);
            s.Wait(i == 0 ? 0.8 : i == looks.Length - 1 ? 1.7 : 1.1);
        }
        MascotControl.CurrentChoice = MascotChoice.Auto;
        SetTheme(ThemePolicy.Default);
    });

    // ---- Only in the tour ----

    private static void OpenDock(PromoStage s, IslandCardType card, double height)
    {
        Tab(s, card);
        s.Part<StackPanel>("CompactContainer").Visibility = Visibility.Collapsed;
        s.Expanded.Visibility = Visibility.Visible;
        s.Expanded.Width = 620; s.Expanded.Height = height;
    }

    private void Tasks()
    {
        using var s = Stage("tasks");
        Article(s);
        OpenDock(s, IslandCardType.Today, 392);
        var service = new TasksService(Path.Combine(TestDataIsolation.Root, Guid.NewGuid().ToString("N"), "tasks.json"));
        service.AddTaskWithNaturalLanguage("Dentist tomorrow 10:00");
        Set(s.Model, "_tasksService", service);
        Set(s.Model, "_fastingService", new FastingService(Path.Combine(TestDataIsolation.Root, Guid.NewGuid().ToString("N") + ".json")));
        s.Model.Settings.SecondClockCity = "London";
        var card = new TodayCardView();
        Set(card, "_owner", s.Model);
        Set(card, "_selected", DateTime.Today);
        Set(card, "_month", new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1));
        Call(card, "Render");
        Call(card, "Week_Click", card, new RoutedEventArgs());
        var input = (TextBox)card.FindName("TaskInputBox");
        // What the card reads from the real clock and the PC's region says the scene's own time instead.
        void Show()
        {
            for (int pass = 0; pass < 2; pass++)
            {
                card.InvalidateMeasure(); card.Measure(new Size(589, 328)); card.Arrange(new Rect(0, 0, 589, 328));
                card.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
                card.UpdateLayout();
                ((TextBlock)card.FindName("MonthLabel")).Text = Now.ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture);
                ((TextBlock)card.FindName("SecondClockText")).Text = "London 01:24";
                ((TextBlock)card.FindName("CalendarStatusText")).Text = "";
                foreach (var line in CardPicture.Descendants(card).OfType<TextBlock>().Where(l => System.Text.RegularExpressions.Regex.IsMatch(l.Text, @"in \d+h \d+m")).ToList())
                    line.Text = System.Text.RegularExpressions.Regex.Replace(line.Text, @"in (\d+)h \d+m", m => int.Parse(m.Groups[1].Value) < 48 ? "in 23h 36m" : UntilGym);
            }
            s.ShowCard(card, 620, 392);
        }
        Show();
        s.Point(610 + Dx, 440);
        s.Wait(1.0);
        var at = s.InCard(input, 60, input.ActualHeight / 2);
        s.Move(at.X, at.Y, 0.6);
        s.Tap();
        s.Wait(0.2);
        s.Move(at.X - 100, at.Y + 12, 0.35);   // out of the way of the line under the box
        const string text = "Gym every Monday 7:00";
        for (int i = 1; i <= text.Length; i++)
        {
            input.Text = text[..i];
            Show();
            if (text[i - 1] != ' ') s.Cue("key");
            s.Wait(0.067);
        }
        s.Wait(0.7);
        s.Cue("enter");
        service.AddTaskWithNaturalLanguage(text);
        input.Text = "";
        Call(card, "Render");
        Show();
        s.Wait(1.7);
    }

    private void Stats()
    {
        using var s = Stage("stats");
        Article(s);
        double[] Wave(int seed, double middle, double swing) { var random = new Random(seed); double v = middle; return [.. Enumerable.Range(0, 90).Select(i => v = Math.Clamp(v + (middle - v) * 0.25 + (random.NextDouble() - 0.5) * swing, 2, 97))]; }
        double[] cpu = Wave(3, 34, 30), gpu = Wave(5, 58, 26), down = Wave(8, 46, 44), up = Wave(9, 14, 12);
        PointCollection Points(IEnumerable<ChartPoint> points) => new(points.Select(p => new Point(p.X, p.Y)));
        FrameworkElement card = null!;
        void Show(string module, int now)
        {
            var c = cpu[..now].TakeLast(60).ToArray(); var g = gpu[..now].TakeLast(60).ToArray();
            var d = down[..now].TakeLast(60).Select(v => v * 180_000).ToArray(); var u = up[..now].TakeLast(60).Select(v => v * 90_000).ToArray();
            var (cpuLine, cpuFill) = HardwareChartMath.BuildAreaSeries(new Queue<double>(c), 220, 100, 100);
            var (gpuLine, gpuFill) = HardwareChartMath.BuildAreaSeries(new Queue<double>(g), 220, 100, 100);
            var net = HardwareChartMath.BuildMirroredSeries(new Queue<double>(d), new Queue<double>(u), 220, 152);
            var stats = new HardwareStats
            {
                CpuUsage = (float)c[^1], CpuTemp = 58, CpuTemperatureReading = new AlertReading(58, "sample", DateTimeOffset.UtcNow), CpuName = "Desktop CPU", CpuSpeedGhz = 4.1 + c[^1] / 300, CpuMaxGhz = 5, LogicalCores = 16, CpuClockStatus = "",
                UserCpuPercent = c[^1] * 0.7, SystemCpuPercent = c[^1] * 0.3, IdleCpuPercent = 100 - c[^1],
                GpuUsage = (float)g[^1], GpuTemp = 63, GpuTemperatureReading = new AlertReading(63, "sample", DateTimeOffset.UtcNow), GpuName = "Desktop GPU", GpuPowerWatts = 142, GpuClockMhz = 2310, UsedVramGb = 5.2f, TotalVramGb = 12, GpuEngine3DPercent = (float)g[^1], GpuEngineCopyPercent = 6, GpuEngineDecodePercent = 18, GpuEngineEncodePercent = 0, GpuDriverVersion = "1.0",
                RamUsagePercent = 47, UsedRamGb = 15.1f, TotalRamGb = 32, FormattedDiskSpeed = "4.2 MB/s",
                NetDownloadBytesPerSec = d[^1], NetUploadBytesPerSec = u[^1], NetworkPingMs = 9, NetInterfaceName = "Ethernet", NetIpAddress = "192.168.1.20", NetSessionReceivedText = "1.8 GB", NetSessionSentText = "240 MB",
                NetUsageTodayText = "2.4 GB", NetUsageMonthText = "96 GB", NetUsageYearText = "1.1 TB", NetUsageAllTimeText = "1.1 TB", NetPeakDownloadText = "14.2 MB/s", NetPeakUploadText = "2.1 MB/s", NetChartScaleText = HardwareStats.FormatRate(net.NiceCeiling),
                CpuHistoryPoints = Points(cpuLine), CpuHistoryFillPoints = Points(cpuFill), GpuHistoryPoints = Points(gpuLine), GpuHistoryFillPoints = Points(gpuFill),
                NetHistoryPoints = Points(net.UpLine), NetHistoryFillPoints = Points(net.UpFill), NetUploadHistoryPoints = Points(net.DownLine), NetUploadHistoryFillPoints = Points(net.DownFill),
                CpuChipSparkPoints = Points(HardwareChartMath.BuildChipSparkline(c, 100)), GpuChipSparkPoints = Points(HardwareChartMath.BuildChipSparkline(g, 100)), NetChipSparkPoints = Points(HardwareChartMath.BuildChipSparkline(d, d.Max())),
            };
            for (int i = 0; i < 16; i++) stats.CoreUsages.Add(new CoreUsageItem { CoreIndex = i, Usage = Math.Clamp(c[^1] + 28 * Math.Sin(i * 2.3 + now * 1.7), 3, 98) });
            foreach (var (name, part) in new[] { ("Editor", 0.42), ("Browser", 0.27), ("Music", 0.08), ("Chat", 0.05) }) stats.TopProcesses.Add(new ProcessMetricItem { Name = name, DisplayName = name, CpuPercent = c[^1] * part, ValueText = $"{c[^1] * part:0.0}%" });
            s.Model.Settings.ActiveSystemModule = module;
            Set(s.Model, "_hardwareStats", stats);
            var view = new HardwareCardView { DataContext = s.Model };
            view.Measure(new Size(589, 281)); view.Arrange(new Rect(0, 0, 589, 281));
            foreach (var host in CardPicture.Descendants(view).OfType<TabTransitionHost>().ToList()) { host.SelectedKey = module; host.Settle(); }
            view.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
            view.UpdateLayout();
            // Never the uptime of the PC that draws the film.
            string uptime = stats.SystemUptimeText;
            foreach (var line in CardPicture.Descendants(view).OfType<TextBlock>().Where(l => l.Text == uptime).ToList()) line.Text = "2d 6h";
            card = view;
            s.ShowCard(view, 620, 345);
        }
        OpenDock(s, IslandCardType.Hardware, 345);
        s.Changed("IsHardwareActive");
        s.Point(600 + Dx, 440);
        int at = 62;
        void Run(string module, int seconds) { for (int i = 0; i < seconds; i++) { Show(module, at++); s.Play(0.6, _ => { }); } }
        Run("CPU", 4);
        foreach (string module in new[] { "GPU", "Network" })
        {
            var chip = ((Panel)((FrameworkElement)card.FindName("HardwareModuleStrip"))).Children.OfType<Border>().First(b => (string?)b.Tag == module);
            var place = s.InCard(chip);
            s.Move(place.X, place.Y, 0.5);
            s.Tap();
            s.Play(0.08, _ => { });
            Run(module, 4);
        }
    }

    private void Drop()
    {
        using var s = Stage("drop");
        Article(s);
        string folder = Path.Combine(TestDataIsolation.Root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var shelf = new FileShelfService();
        foreach (string name in new[] { "Boarding pass.pdf", "Beach.jpg" })
        {
            File.WriteAllBytes(Path.Combine(folder, name), new byte[name.Length * 21_000]);
            shelf.AddFile(Path.Combine(folder, name));
        }
        // As in ReadmePictureTests: the page is only pretended to run, with an address and key that lead nowhere.
        var server = typeof(FileShelfService).GetField("_server", Private)!.GetValue(shelf)!;
        server.GetType().GetProperty("Url")!.SetValue(server, "http://192.168.1.20:51234/#" + new string('0', 64));
        server.GetType().GetProperty("IsRunning")!.SetValue(server, true);
        server.GetType().GetProperty("Status")!.SetValue(server, "Ready — each transfer needs approval on this PC");
        try
        {
            Set(s.Model, "_fileShelfService", shelf);
            OpenDock(s, IslandCardType.FileShelf, 410);
            s.Changed("IsFileShelfActive");
            FileShelfCardView card = null!;
            void Show()
            {
                card = new FileShelfCardView { DataContext = s.Model };
                card.Measure(new Size(589, 346)); card.Arrange(new Rect(0, 0, 589, 346)); card.UpdateLayout();
                var address = CardPicture.Descendants(card).OfType<ComboBox>().Single();
                address.ItemsSource = new[] { "192.168.1.20" };
                address.SelectedIndex = 0;
                s.ShowCard(card, 620, 410);
            }
            Show();
            s.Point(330 + Dx, 470);
            s.Wait(1.4);
            foreach (var file in shelf.ShelfFiles.ToList())
            {
                var button = CardPicture.Descendants(card).OfType<Button>().First(b => ReferenceEquals(b.DataContext, file) && b.ActualWidth > 60);
                var at = s.InCard(button);
                s.Move(at.X, at.Y, 0.6);
                s.Tap();
                s.Wait(0.08);
                s.Model.ShareShelfFile(file, true);
                Show();
                s.Wait(0.8);
            }
            s.Wait(1.0);
        }
        finally { server.GetType().GetProperty("IsRunning")!.SetValue(server, false); }
    }

    private void Privacy()
    {
        using var s = Stage("privacy");
        Article(s);
        s.Pill.Width = Agents(s, "10:24", Claude(AiAgentState.Working, AiAgentStep.Editing), Codex);
        StartSong(s);
        var art = s.Model.CurrentMedia.AlbumArt;
        Set(s.Model, "_currentMedia", new MediaInfo());
        s.Wait(0.8);
        var now = DateTime.Today.AddHours(10.4);
        const PrivacyScreenNotificationDetail detail = PrivacyScreenNotificationDetail.FullPreview;
        (string Source, string Sender, string Text, string Color)[] messages = [("WhatsApp", "Ana", "Dinner tomorrow at 19:00?", "#25D366"), ("Email", "Example Store", "Your order is on its way", "#4DA3FF"), ("Discord", "Book club", "Chapter 4 for next week", "#5865F2")];
        var notes = PrivacyScreenPolicy.BuildNotifications(messages.Select((m, i) => new PrivacyNotificationInput(m.Source, m.Source, m.Sender, m.Text, now.AddMinutes(-7 * i), m.Color)), detail, 6);
        Image Draw(int line, double part)
        {
            var snapshot = new PrivacyScreenSnapshot(new WeatherInfo { Temperature = 9, IconKind = "PartlyCloudy" }, "9°C · Partly cloudy", "Dhuhr 1h 18m", "Standup · in 8 min", "雨の改札 — Kuro (sample)", notes, detail)
            {
                SongTitle = "雨の改札", SongArtist = "Kuro (sample)", AlbumArt = art, Song = () => (part, string.Concat(Song[line].Select(w => w.Text))),
                Hours = Enumerable.Range(1, 5).Select(i => new HourlyForecast { Time = now.Date.AddHours(10 + i), Temp = 9 + i, IconKind = i < 4 ? "PartlyCloudy" : "Rain" }).ToList(),
                Meetings = [new("10:32", "Standup · in 8 min", true), new("16:00", "Busy", false)],
                Prayers = [new("Fajr", "05:14", "", true, false), new("Dhuhr", "11:42", "1h 18m", false, true), new("Asr", "14:16", "", false, false), new("Maghrib", "16:35", "", false, false), new("Isha", "18:05", "", false, false)],
            };
            var view = new PrivacyScreenView();
            view.Start(ThemePolicy.Default, "Auto", PrivacyScreenSize.Large, "Click or press Esc to wake", () => snapshot);
            view.Stop();
            var frame = new Border { Background = Brushes.Black, Child = view, Width = 1280, Height = 1280 * H / W };
            frame.Measure(new Size(1280, frame.Height)); frame.Arrange(new Rect(0, 0, 1280, frame.Height)); frame.UpdateLayout();
            view.Stop();
            ((TextBlock)view.FindName("ClockText")).Text = "10:24";
            ((TextBlock)view.FindName("DateText")).Text = Day;
            return s.Cover(frame, 1280, frame.Height);
        }
        var screen = Draw(0, 0.28);
        s.Cue("look");
        s.Play(0.5, p => screen.Opacity = p);
        s.Wait(1.8);
        Draw(1, 0.3);
        s.Wait(1.8);
    }

    [Fact] public void TourNeeds() => Tour(Needs);
    [Fact] public void TourOpen() => Tour(Open);
    [Fact] public void TourType() => Tour(Type);
    [Fact] public void TourLyrics() => Tour(Lyrics);
    [Fact] public void TourWorld() => Tour(World);
    [Fact] public void TourDesk() => Tour(Desk);
    [Fact] public void TourYours() => Tour(Yours);
    [Fact] public void TourTasks() => Film(() => Tour(Tasks));
    [Fact] public void TourStats() => Film(() => Tour(Stats));
    [Fact] public void TourDrop() => Film(() => Tour(Drop));
    [Fact] public void TourPrivacy() => Film(() => Tour(Privacy));

    /// <summary>Mochi alone, for the last card of the video.</summary>
    [Fact]
    public void Icon() => Film(() =>
    {
        AppResources.Load();
        SetTheme(ThemePolicy.Default);
        var mascot = new MascotControl { Width = 440, Height = 382, ShowCornerBadge = false };
        var frame = new Border { Child = mascot, Padding = new Thickness(36, 65, 36, 65) };
        frame.Measure(new Size(512, 512));
        frame.Arrange(new Rect(0, 0, 512, 512));
        var picture = new System.Windows.Media.Imaging.RenderTargetBitmap(512, 512, 96, 96, PixelFormats.Pbgra32);
        picture.Render(frame);
        var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
        png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(picture));
        using var file = File.Create(Path.Combine(Environment.GetEnvironmentVariable("MOCHIDOCK_FILM")!, "mochi.png"));
        png.Save(file);
    });
}
