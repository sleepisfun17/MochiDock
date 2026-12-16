using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MochiDock.Core;
using MochiDock.Services;
using MochiDock.ViewModels;
using Button = System.Windows.Controls.Button;
using Image = System.Windows.Controls.Image;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Orientation = System.Windows.Controls.Orientation;
using UserControl = System.Windows.Controls.UserControl;

namespace MochiDock.Views.Cards;

/// <summary>One game on the Games tab. <see cref="Riot"/> is set for the built-in Riot account tiles, <see cref="Path"/> for added games.</summary>
public sealed record GameTile(string Key, string Name, string Path, RiotGame? Riot, GameStats Stats, double? Fps, IReadOnlyList<GameSessionRecord>? Sessions = null, string IconPath = "");

public sealed record GamesModel(IReadOnlyList<GameTile> Tiles);

public partial class GamesCardView : UserControl
{
    private static readonly Dictionary<string, ImageSource?> Icons = new(StringComparer.OrdinalIgnoreCase);
    private MainViewModel? _viewModel;
    private GamesModel _model = new(Array.Empty<GameTile>());
    private string? _selected;

    public GamesCardView()
    {
        InitializeComponent();
        AddButton.Click += (s, e) => App.OpenSettings(SettingsSections.Gaming);
        Loaded += (s, e) => { Attach(); Reload(); };
        Unloaded += (s, e) => Detach();
        DataContextChanged += (s, e) => { if (IsLoaded) { Attach(); Reload(); } };
        IsVisibleChanged += (s, e) => { if (IsVisible) Reload(); else _selected = null; };
    }

    private void Attach()
    {
        Detach();
        _viewModel = DataContext as MainViewModel;
        if (_viewModel == null) return;
        _viewModel.SettingsChanged += OnSettingsChanged;
        _viewModel.PropertyChanged += OnViewModelChanged;
    }

    private void Detach()
    {
        if (_viewModel == null) return;
        _viewModel.SettingsChanged -= OnSettingsChanged;
        _viewModel.PropertyChanged -= OnViewModelChanged;
        _viewModel = null;
    }

    private void OnSettingsChanged(SettingsApply effects) => Dispatcher.BeginInvoke(Reload);

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.PlaytimeTodayText)) Dispatcher.BeginInvoke(Reload);
    }

    private void Reload()
    {
        if (_viewModel is not { } vm) return;
        var tiles = new List<GameTile>();
        if (vm.Settings.EnableRiotSwitcher)
            foreach (var (game, name) in new[] { (RiotGame.LeagueOfLegends, "League of Legends"), (RiotGame.Valorant, "VALORANT") })
                tiles.Add(new GameTile("riot:" + game, name, "", game, vm.StatsFor(GameShortcuts.Names(game)), vm.AverageFpsFor(GameShortcuts.Names(game)), vm.SessionsFor(GameShortcuts.Names(game))));
        foreach (var shortcut in vm.Settings.GameShortcuts)
            tiles.Add(new GameTile(shortcut.Path, shortcut.Name, shortcut.Path, null, vm.StatsFor(GameShortcuts.Names(shortcut)), vm.AverageFpsFor(GameShortcuts.Names(shortcut)), vm.SessionsFor(GameShortcuts.Names(shortcut)), shortcut.IconPath));
        Render(new GamesModel(tiles));
    }

    public void Render(GamesModel model)
    {
        _model = model;
        var selected = model.Tiles.FirstOrDefault(t => t.Key == _selected);
        Tiles.Children.Clear();
        Detail.Children.Clear();
        Empty.Visibility = model.Tiles.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Tiles.Visibility = selected == null ? Visibility.Visible : Visibility.Collapsed;
        Detail.Visibility = selected != null ? Visibility.Visible : Visibility.Collapsed;
        if (selected != null) ShowDetail(selected);
        else
        {
            foreach (var tile in model.Tiles) Tiles.Children.Add(Tile(tile));
            if (model.Tiles.Count > 0 && DataContext is MainViewModel)
            {
                var addMore = new Button { Content = "+ Add game", Style = (Style)FindResource("ActionButton"), Margin = new Thickness(4), VerticalAlignment = VerticalAlignment.Center };
                addMore.Click += (_, _) => AddButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Tiles.Children.Add(addMore);
            }
        }
    }

    private UIElement Tile(GameTile tile)
    {
        var body = new StackPanel();
        var head = new DockPanel();
        var icon = Icon(tile);
        DockPanel.SetDock(icon, Dock.Left);
        head.Children.Add(icon);
        var name = Text(tile.Name, "CardHeadingText");
        name.VerticalAlignment = VerticalAlignment.Center;
        name.ToolTip = tile.Name;
        name.FontSize = 13;
        head.Children.Add(name);
        body.Children.Add(head);
        var today = Text($"Today {PlaytimeFormat.Duration(tile.Stats.Today)} · Week {PlaytimeFormat.Duration(tile.Stats.Week)}", "CardCaptionText");
        today.Margin = new Thickness(0, 8, 0, 0);
        body.Children.Add(today);
        body.Children.Add(Text(LastPlayed(tile.Stats.LastPlayed), "CardCaptionText", "IslandMutedInkBrush"));
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        buttons.Children.Add(Action("Play", "Start " + tile.Name, button => Play(tile, button)));
        buttons.Children.Add(Action("Stats", "Playtime of " + tile.Name, _ => { _selected = tile.Key; Render(_model); }));
        body.Children.Add(buttons);
        var card = Card(body);
        card.Width = 188;
        card.Margin = new Thickness(0, 0, 8, 8);
        return card;
    }

    private void ShowDetail(GameTile tile)
    {
        var head = new DockPanel();
        var back = Action("‹ Back", "Back to all games", _ => { _selected = null; Render(_model); });
        DockPanel.SetDock(back, Dock.Left);
        head.Children.Add(back);
        var play = Action("Play", "Start " + tile.Name, button => Play(tile, button));
        play.Margin = new Thickness(0);
        DockPanel.SetDock(play, Dock.Right);
        head.Children.Add(play);
        var icon = Icon(tile);
        DockPanel.SetDock(icon, Dock.Left);
        head.Children.Add(icon);
        var name = Text(tile.Name, "CardHeadingText");
        name.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(name);
        Detail.Children.Add(head);

        var totals = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4, Margin = new Thickness(0, 10, 0, 0) };
        foreach (var (label, seconds) in new[] { ("Today", tile.Stats.Today), ("This week", tile.Stats.Week), ("30 days", tile.Stats.Month), ("All time", tile.Stats.AllTime) })
        {
            var cell = new StackPanel();
            cell.Children.Add(Text(label, "CardSectionLabel"));
            cell.Children.Add(Text(PlaytimeFormat.Duration(seconds), "CardHeadingText"));
            totals.Children.Add(cell);
        }
        Detail.Children.Add(totals);

        const double chartHeight = 84;
        double peak = tile.Stats.Daily.DefaultIfEmpty(0).Max();
        var chart = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Height = chartHeight, Margin = new Thickness(0, 12, 0, 0) };
        for (int i = 0; i < tile.Stats.Daily.Count; i++)
        {
            double seconds = tile.Stats.Daily[i];
            var bar = new Border
            {
                Height = seconds > 0 ? Math.Max(3, chartHeight * seconds / peak) : 2,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(2, 0, 2, 0),
                CornerRadius = new CornerRadius(2),
                ToolTip = $"{DateDisplay.Full(DateTime.Today.AddDays(i - tile.Stats.Daily.Count + 1))}: {PlaytimeFormat.Duration(seconds)}",
            };
            bar.SetResourceReference(Border.BackgroundProperty, seconds > 0 ? "IslandHighlightBrush" : "IslandSubCardBorderBrush");
            chart.Children.Add(bar);
        }
        Detail.Children.Add(chart);

        var fps = tile.Fps is { } average ? $"Average {average:0} FPS in recent sessions · " : "";
        var foot = Text(fps + LastPlayed(tile.Stats.LastPlayed), "CardCaptionText", "IslandMutedInkBrush");
        foot.Margin = new Thickness(0, 8, 0, 0);
        Detail.Children.Add(foot);

        if (tile.Sessions is { Count: > 0 } sessions)
        {
            var heading = Text("RECENT SESSIONS", "CardSectionLabel");
            heading.Margin = new Thickness(0, 14, 0, 4);
            Detail.Children.Add(heading);
            foreach (var session in sessions.Take(SessionRowsShown)) Detail.Children.Add(SessionRow(tile, session));
            if (sessions.Count > SessionRowsShown)
                Detail.Children.Add(Text($"+{sessions.Count - SessionRowsShown} older sessions kept", "CardCaptionText", "IslandMutedInkBrush"));
        }
    }

    private const int SessionRowsShown = 8;

    // One finished session: the game's icon, when it was played and for how long, then average FPS and 1% low. The tooltip has the match line and the trend.
    private static UIElement SessionRow(GameTile tile, GameSessionRecord session)
    {
        var row = new Grid { Margin = new Thickness(0, 3, 0, 3), ToolTip = session.RowToolTip };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var icon = Icon(tile, 20);
        row.Children.Add(icon);

        string when = session.StartedAt.Date == DateTime.Today ? "Today" : session.StartedAt.Date == DateTime.Today.AddDays(-1) ? "Yesterday" : DateDisplay.Short(session.StartedAt);
        var text = Text($"{when} {session.StartedAt:t} · {GameSessionFormat.Duration(session.Seconds)}", "CardCaptionText", "IslandSecondaryInkBrush");
        text.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(text, 1);
        row.Children.Add(text);

        var fps = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        fps.SetResourceReference(StyleProperty, "CardCaptionText");
        fps.SetResourceReference(TextBlock.ForegroundProperty, "IslandInkBrush");
        fps.Inlines.Add(new System.Windows.Documents.Run($"{session.AverageFps:0}"));
        var unit = new System.Windows.Documents.Run($" fps · {session.Low1Fps:0} low");
        unit.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "IslandMutedInkBrush");
        fps.Inlines.Add(unit);
        Grid.SetColumn(fps, 2);
        row.Children.Add(fps);
        return row;
    }

    private async void Play(GameTile tile, Button button)
    {
        button.IsEnabled = false;
        Message.Visibility = Visibility.Collapsed;
        try
        {
            var problem = tile.Riot is { } game ? await RiotAccountService.Instance.LaunchAsync(game) : GameLauncher.Launch(tile.Path);
            Message.Text = problem;
            Message.Visibility = problem.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        finally { button.IsEnabled = true; }
    }

    private static string LastPlayed(DateTime? day) =>
        day is not { } d ? "Not played yet"
        : d == DateTime.Today ? "Last played today"
        : d == DateTime.Today.AddDays(-1) ? "Last played yesterday"
        : "Last played " + DateDisplay.Full(d);

    private static TextBlock Text(string text, string style, string? brush = null)
    {
        var block = new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis };
        block.SetResourceReference(StyleProperty, style);
        if (brush != null) block.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return block;
    }

    private static Button Action(string label, string tip, Action<Button> click)
    {
        var button = new Button { Content = label, ToolTip = tip, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(10, 3, 10, 3) };
        System.Windows.Automation.AutomationProperties.SetName(button, tip);
        button.SetResourceReference(StyleProperty, "ActionButton");
        button.Click += (s, e) => click(button);
        return button;
    }

    private static Border Card(UIElement content)
    {
        var border = new Border { Child = content, Padding = new Thickness(10), CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1) };
        border.SetResourceReference(Border.BorderBrushProperty, "IslandSubCardBorderBrush");
        return border;
    }

    // The program's own icon, or its first letter when it has none.
    private static FrameworkElement Icon(GameTile tile, double size = 28)
    {
        var margin = new Thickness(0, 0, 8, 0);
        if (ResolveIconSource(tile) is { } iconPath && LoadIcon(iconPath) is { } source)
            return new Image { Source = source, Width = size, Height = size, Margin = margin };
        var letter = Text(tile.Name.Length > 0 ? tile.Name[..1].ToUpperInvariant() : "?", "CardHeadingText");
        letter.HorizontalAlignment = HorizontalAlignment.Center;
        letter.VerticalAlignment = VerticalAlignment.Center;
        if (size < 28) letter.FontSize = 11;
        var badge = new Border { Child = letter, Width = size, Height = size, CornerRadius = new CornerRadius(size / 4), Margin = margin };
        badge.SetResourceReference(Border.BackgroundProperty, "IslandHighlightSubtleBrush");
        return badge;
    }

    private static string? ResolveIconSource(GameTile tile)
    {
        if (!string.IsNullOrWhiteSpace(tile.IconPath) && File.Exists(tile.IconPath))
            return tile.IconPath;
        if (tile.Path.Length > 0)
        {
            if (tile.Path.EndsWith(".url", StringComparison.OrdinalIgnoreCase) && File.Exists(tile.Path))
            {
                try
                {
                    foreach (var line in File.ReadLines(tile.Path))
                    {
                        if (line.StartsWith("IconFile=", StringComparison.OrdinalIgnoreCase))
                        {
                            var iconFile = Environment.ExpandEnvironmentVariables(line["IconFile=".Length..].Trim().Trim('"'));
                            if (File.Exists(iconFile)) return iconFile;
                        }
                    }
                }
                catch { }
            }
            return tile.Path;
        }
        if (tile.Riot is { } riot) return FindRiotExe(riot);
        return null;
    }

    private static string? FindRiotExe(RiotGame game)
    {
        try
        {
            var installs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Riot Games", "RiotClientInstalls.json");
            if (!File.Exists(installs)) return null;
            using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(installs));
            if (!doc.RootElement.TryGetProperty("associated_client", out var clients) || clients.ValueKind != System.Text.Json.JsonValueKind.Object) return null;
            string folderHint = game == RiotGame.LeagueOfLegends ? "League of Legends" : "VALORANT";
            string[] candidates = game == RiotGame.LeagueOfLegends
                ? ["LeagueClient.exe", Path.Combine("Game", "League of Legends.exe")]
                : ["VALORANT.exe", Path.Combine("ShooterGame", "Binaries", "Win64", "VALORANT-Win64-Shipping.exe")];
            foreach (var prop in clients.EnumerateObject())
            {
                if (!prop.Name.Contains(folderHint, StringComparison.OrdinalIgnoreCase)) continue;
                foreach (var rel in candidates)
                {
                    var full = Path.Combine(prop.Name, rel);
                    if (File.Exists(full)) return full;
                }
            }
        }
        catch { }
        return null;
    }

    private static ImageSource? LoadIcon(string path)
    {
        if (Icons.TryGetValue(path, out var cached)) return cached;
        ImageSource? source = null;
        try
        {
            if (File.Exists(path))
            {
                string ext = Path.GetExtension(path);
                if (ext.Equals(".png", StringComparison.OrdinalIgnoreCase) || ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) || ext.Equals(".bmp", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".ico", StringComparison.OrdinalIgnoreCase))
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.UriSource = new Uri(path);
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.DecodePixelWidth = 64;
                    bmp.EndInit();
                    bmp.Freeze();
                    source = bmp;
                }
                else if (System.Drawing.Icon.ExtractAssociatedIcon(path) is { } icon)
                {
                    using (icon)
                    {
                        source = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                        source.Freeze();
                    }
                }
            }
        }
        catch (Exception ex) { AppLog.Warn("Games", ex); }
        return Icons[path] = source;
    }
}
