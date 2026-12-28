using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using MochiDock.Controls;
using MochiDock.Core;

namespace MochiDock.Views.Cards;

/// <summary>The World clock page of the Today card. It shows the time now until the user drags to another time of the day.</summary>
public partial class WorldClockPage : System.Windows.Controls.UserControl
{
    private const double NameWidth = 104, TimeWidth = 54, Gap = 10, TallestRow = 46;

    private IReadOnlyList<WorldClockCity> _cities = [];
    private WorldClockDay? _day;
    private DateTimeOffset? _at;   // null: now

    public WorldClockPage()
    {
        InitializeComponent();
        foreach (var (kind, text) in new[] { (WorldClockHour.Work, "9–18"), (WorldClockHour.Awake, "Awake"), (WorldClockHour.Asleep, "Asleep") })
        {
            LegendPanel.Children.Add(new WorldClockBar { Hours = [kind], Width = 9, Height = 9, Margin = new Thickness(12, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center });
            LegendPanel.Children.Add(new TextBlock { Text = text, Style = (Style)FindResource("CardCaptionText"), VerticalAlignment = VerticalAlignment.Center });
        }
    }

    /// <summary>Back to the time now; the next <see cref="Show"/> draws it.</summary>
    public void Reset()
    {
        if (Timeline.IsMouseCaptured) Timeline.ReleaseMouseCapture();
        _at = null;
    }

    public void Show(IReadOnlyList<WorldClockCity> cities) => Show(cities, DateTimeOffset.Now, TimeZoneInfo.Local);

    internal void Show(IReadOnlyList<WorldClockCity> cities, DateTimeOffset now, TimeZoneInfo local)
    {
        _cities = cities;
        var day = WorldClock.Build(now, _at ?? now, local, cities);
        if (_at is { } chosen && !day.Contains(chosen))   // a new day began
        {
            _at = null;
            day = WorldClock.Build(now, now, local, cities);
        }
        Render(day, _at ?? now);
    }

    private void Render(WorldClockDay day, DateTimeOffset at)
    {
        _day = day;
        NowButton.Visibility = _at == null ? Visibility.Hidden : Visibility.Visible;
        while (RowsPanel.Children.Count > day.Rows.Count) RowsPanel.Children.RemoveAt(RowsPanel.Children.Count - 1);
        while (RowsPanel.Children.Count < day.Rows.Count) RowsPanel.Children.Add(new Row(this));
        for (int i = 0; i < day.Rows.Count; i++) ((Row)RowsPanel.Children[i]).Show(day.Rows[i]);
        bool none = day.Rows.Count < 2;
        FooterPanel.Visibility = none ? Visibility.Collapsed : Visibility.Visible;
        EmptyPanel.Visibility = none ? Visibility.Visible : Visibility.Collapsed;
        SharedText.Text = day.Shared;
        AutomationProperties.SetName(Timeline, "Time of day, use the left and right arrow keys. " + string.Join(". ", day.Rows.Select(r => r.Spoken)));
        _shownAt = at;
        Fit();
    }

    private DateTimeOffset _shownAt;
    private double BarsWidth => Math.Max(0, Timeline.ActualWidth - NameWidth - TimeWidth - 2 * Gap);

    private void Fit()
    {
        if (_day == null || Timeline.ActualHeight <= 0) return;
        double height = Math.Min(TallestRow, Math.Floor(Timeline.ActualHeight / _day.Rows.Count));
        foreach (Row row in RowsPanel.Children) row.Height = height;
        AtMarker.Height = Math.Max(0, height * _day.Rows.Count - 4);
        AtMarker.Margin = new Thickness(NameWidth + Gap + _day.PartOf(_shownAt) * BarsWidth - 1, 0, 0, 0);
    }

    private void Timeline_SizeChanged(object sender, SizeChangedEventArgs e) => Fit();

    // ---- Looking at another time ----

    private void LookAt(DateTimeOffset? at)
    {
        _at = at;
        Show(_cities);
    }

    private void LookAt(System.Windows.Point point)
    {
        if (_day != null && BarsWidth > 0) LookAt(_day.At((point.X - NameWidth - Gap) / BarsWidth));
    }

    private void Timeline_MouseDown(object sender, MouseButtonEventArgs e)
    {
        Timeline.Focus();
        // The capture also keeps the dock open while the pointer leaves it.
        if (Timeline.CaptureMouse()) LookAt(e.GetPosition(Timeline));
        e.Handled = true;
    }

    private void Timeline_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (Timeline.IsMouseCaptured) LookAt(e.GetPosition(Timeline));
    }

    private void Timeline_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (Timeline.IsMouseCaptured) Timeline.ReleaseMouseCapture();
        e.Handled = true;
    }

    private void Timeline_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (_day == null || e.Key is not (Key.Left or Key.Right or Key.Home)) return;
        LookAt(e.Key == Key.Home ? null : _day.Next(_shownAt, e.Key == Key.Right ? 1 : -1));
        e.Handled = true;
    }

    private void Now_Click(object sender, RoutedEventArgs e)
    {
        Timeline.Focus();   // the button hides
        LookAt((DateTimeOffset?)null);
    }

    private void AddCities_Click(object sender, RoutedEventArgs e) => App.OpenSettings("world-clock");

    /// <summary>The name with the day there, the hours, and the time.</summary>
    private sealed class Row : Grid
    {
        private readonly TextBlock _name, _detail, _time;
        private readonly WorldClockBar _bar = new() { Height = 20, VerticalAlignment = VerticalAlignment.Center };

        public Row(FrameworkElement owner)
        {
            foreach (var width in new[] { new GridLength(NameWidth), new GridLength(Gap), new GridLength(1, GridUnitType.Star), new GridLength(Gap), new GridLength(TimeWidth) })
                ColumnDefinitions.Add(new ColumnDefinition { Width = width });
            TextBlock Text(string style, string size) => new() { Style = (Style)owner.FindResource(style), FontSize = (double)owner.FindResource(size), TextTrimming = TextTrimming.CharacterEllipsis };
            _name = Text("CardBodyText", "IslandBodyFontSize");
            _detail = Text("CardCaptionText", "IslandSmallFontSize");
            _time = Text("CardHeadingText", "IslandHeadingFontSize");
            _time.TextTrimming = TextTrimming.None;
            _time.HorizontalAlignment = System.Windows.HorizontalAlignment.Right;
            _time.VerticalAlignment = VerticalAlignment.Center;
            System.Windows.Documents.Typography.SetNumeralAlignment(_time, FontNumeralAlignment.Tabular);
            var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _name, _detail } };
            SetColumn(_bar, 2);
            SetColumn(_time, 4);
            Children.Add(names);
            Children.Add(_bar);
            Children.Add(_time);
        }

        public void Show(WorldClockRow row)
        {
            (_name.Text, _detail.Text, _time.Text) = (row.Name, row.Detail, row.Time);
            _name.ToolTip = row.Name;
            _bar.Midnight = row.Midnight;
            _bar.Hours = row.Hours;
        }
    }
}
