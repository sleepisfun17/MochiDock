using System;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MochiDock.Core;
using MochiDock.ViewModels;
using Brush = System.Windows.Media.Brush;
using UserControl = System.Windows.Controls.UserControl;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace MochiDock.Views.Cards;

/// <summary>The Week in review tab.</summary>
public partial class WeekCardView : UserControl
{
    private MainViewModel? _vm;

    public WeekCardView()
    {
        InitializeComponent();
        Loaded += (_, _) => Attach(DataContext as MainViewModel);
        Unloaded += (_, _) => Attach(null);
        IsVisibleChanged += (_, _) => { if (IsVisible) Rebuild(); };
        MochiDock.Services.ThemeService.RedrawOnThemeChange(this, Rebuild);
    }

    private void Attach(MainViewModel? vm)
    {
        if (_vm != null) _vm.ActivityChanged -= OnActivityChanged;
        _vm = vm;
        if (_vm == null) return;
        _vm.ActivityChanged += OnActivityChanged;
        Rebuild();
    }

    private void OnActivityChanged() { if (IsVisible) Rebuild(); }

    private void Week_Checked(object sender, RoutedEventArgs e) => Rebuild();

    // A drawing mistake must not take the app down (an exception in Loaded ends the dispatcher): log it and say so in the card.
    private void Rebuild()
    {
        try { Build(); }
        catch (Exception ex)
        {
            MochiDock.Services.AppLog.Warn("Week card", ex);
            FooterText.Text = "The week could not be drawn. Details are in the log.";
        }
    }

    private void Build()
    {
        if (_vm == null || Tiles == null) return;
        var start = _vm.ThisWeekStart;
        bool last = LastWeekRadio.IsChecked == true;
        if (last) start = start.AddDays(-7);
        Render(_vm.BuildWeekReview(start), last, _vm.CurrentMascotName);
    }

    /// <summary>Draws a week from plain data (no view model needed): the card-design harness calls it with fixtures.</summary>
    public void Render(WeekReviewResult r, bool lastWeek, string mascotName)
    {
        var start = r.Start;
        bool last = lastWeek;
        var t = r.This;
        var p = r.Previous;

        var end = start.AddDays(6);
        RangeText.Text = $"{DateDisplay.Short(start)} – {DateDisplay.Short(end)}" + (last ? "" : " · so far");

        Tiles.Children.Clear();
        Tiles.Children.Add(Tile(FormatMinutes(t.FocusMinutes), "Focus", WeekReview.DeltaMinutesText(t.FocusMinutes, p.FocusMinutes), $"{t.FocusSessions} focus sessions"));
        Tiles.Children.Add(Tile(t.TasksDone.ToString(), "Tasks done", WeekReview.DeltaText(t.TasksDone, p.TasksDone), null));
        Tiles.Children.Add(Tile(t.Meetings.ToString(), "Meetings", WeekReview.DeltaText(t.Meetings, p.Meetings), "From your calendar"));
        Tiles.Children.Add(Tile(FormatMinutes((int)Math.Round(t.GameSeconds / 60)), "Games", WeekReview.DeltaMinutesText(t.GameSeconds / 60, p.GameSeconds / 60), null));
        Tiles.Children.Add(Tile(t.MessagesTotal.ToString(), "Messages", WeekReview.DeltaText(t.MessagesTotal, p.MessagesTotal),
            string.Join("\n", ActivitySource.All.Select(s => $"{s}: {t.Messages.GetValueOrDefault(s)}"))));

        DayBars.Children.Clear();
        int max = Math.Max(1, r.Days.Max(d => d.FocusMinutes));
        foreach (var day in r.Days) DayBars.Children.Add(DayBar(day, max, day.Day == DateTime.Today));

        var parts = new System.Collections.Generic.List<string>();
        if (r.TopMood is { } mood) parts.Add($"Face worn most: {MascotBadge.MoodLabel(mood)}");
        if (r.BestDay is { } best) parts.Add($"Best day: {best:dddd}");
        if (t.Pets > 0) parts.Add($"{mascotName} was petted {t.Pets} time{(t.Pets == 1 ? "" : "s")}");
        FooterText.Text = t.IsEmpty && parts.Count == 0
            ? "Nothing recorded yet. Focus sessions, ticked tasks, messages and games add up here as the week goes on."
            : string.Join(" · ", parts);
    }

    private static string FormatMinutes(int minutes) =>
        minutes >= 60 ? $"{minutes / 60}h {minutes % 60:00}m" : $"{minutes}m";

    private FrameworkElement Tile(string value, string label, string delta, string? tooltip)
    {
        // The tile shows the short change ("+6m", "same"); the whole sentence goes in the tooltip, with the tile's own detail.
        string full = delta;
        delta = delta.Replace(" vs last week", "").Replace("same as last week", "same");
        tooltip = tooltip == null ? full : full + "\n" + tooltip;
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = value, FontSize = 20, FontWeight = (FontWeight)FindResource("IslandHeadingWeight"), Foreground = (Brush)FindResource("IslandInkBrush") });
        panel.Children.Add(new TextBlock { Text = label, Style = (Style)FindResource("CardSectionLabel"), Margin = new Thickness(0, 1, 0, 0) });
        panel.Children.Add(new TextBlock { Text = delta, Style = (Style)FindResource("CardCaptionText"), Foreground = (Brush)FindResource("IslandMutedInkBrush"), Margin = new Thickness(0, 2, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
        return new Border
        {
            Background = (Brush)FindResource("IslandSubCardBackgroundBrush"),
            BorderBrush = (Brush)FindResource("IslandSubCardBorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(10, 8, 8, 8),
            Margin = new Thickness(0, 0, 6, 0),
            Child = panel,
            ToolTip = tooltip,
        };
    }

    private FrameworkElement DayBar(WeekDay day, int max, bool isToday)
    {
        var grid = new Grid { Margin = new Thickness(3, 0, 3, 0) };
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        double height = day.FocusMinutes == 0 ? 3 : 4 + 52.0 * day.FocusMinutes / max;
        var bar = new Border
        {
            Height = height,
            Width = 16,
            CornerRadius = new CornerRadius(4),
            VerticalAlignment = VerticalAlignment.Bottom,
            HorizontalAlignment = HorizontalAlignment.Center,
            Background = (Brush)FindResource(day.IsFuture ? "IslandGaugeTrackBrush" : day.FocusMinutes > 0 ? "IslandAccentBrush" : "IslandGaugeTrackBrush"),
            ToolTip = $"{DateDisplay.Full(day.Day)}\nFocus {FormatMinutes(day.FocusMinutes)} · {day.TasksDone} tasks · {day.MessagesTotal} messages",
        };
        grid.Children.Add(bar);
        var label = new TextBlock
        {
            Text = WeekReview.DayLabel(day.Day),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 3, 0, 0),
            Style = (Style)FindResource("CardCaptionText"),
            Foreground = (Brush)FindResource(isToday ? "IslandAccentBrush" : "IslandMutedInkBrush"),
        };
        Grid.SetRow(label, 1);
        grid.Children.Add(label);
        return grid;
    }
}
