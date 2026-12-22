using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using MochiDock.Core;

namespace MochiDock.Views.Cards;

/// <summary>
/// One tool's 5-hour and weekly limits over the last day, week or month: a legend with a summary, the chart (0 to 100 % used, a dashed line at
/// each weekly reset, a red dot where a limit was used up) and its dates. Geometry comes from <see cref="AiLimitChart.Build"/>; every
/// brush is a theme resource reference. Hovering names the nearest reading.
/// </summary>
public sealed class AiLimitChartView : StackPanel
{
    public const double PlotHeight = 56;
    const string ShortBrush = "IslandBlueBrush", LongBrush = "IslandOrangeBrush";

    readonly Canvas plot = new() { Height = PlotHeight, ClipToBounds = true, Background = Brushes.Transparent };
    readonly Line pointer = new() { Y1 = 0, Y2 = PlotHeight, StrokeThickness = 1, Visibility = Visibility.Collapsed, IsHitTestVisible = false };
    readonly TextBlock readout = new() { FontSize = 10.5, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly IReadOnlyList<LimitSample> samples;
    readonly int days;
    readonly DateTimeOffset now;
    readonly string summary;

    /// <summary>The geometry last drawn (null while there are too few readings); for tests.</summary>
    public AiLimitChartGeometry? Geometry { get; private set; }

    public AiLimitChartView(string group, IEnumerable<LimitSample> history, int days, DateTimeOffset now)
    {
        this.days = days;
        this.now = now;
        samples = AiLimitChart.InSpan(history, days, now);
        summary = samples.Count < 2 ? $"Not enough readings in the last {AiLimitChart.SpanLabel(days)} yet" : AiLimitChart.Describe(AiLimitChart.Summarize(samples));
        Margin = new Thickness(0, 4, 0, 2);

        var legend = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
        if (group.Length > 0) legend.Children.Add(Caption(group + "  ", "IslandInkBrush"));
        AddKey(legend, "5h", ShortBrush);
        AddKey(legend, "Weekly", LongBrush);
        Children.Add(legend);

        readout.Text = summary;
        readout.SetResourceReference(TextBlock.ForegroundProperty, "IslandSecondaryInkBrush");
        System.Windows.Documents.Typography.SetNumeralAlignment(readout, FontNumeralAlignment.Tabular);
        Children.Add(readout);
        System.Windows.Automation.AutomationProperties.SetName(this, $"{(group.Length > 0 ? group + " usage" : "Usage")} history, {AiLimitChart.SpanLabel(days)}: {summary}");
        if (samples.Count < 2) return;

        plot.Margin = new Thickness(0, 3, 0, 0);
        plot.SizeChanged += (_, _) => Redraw();
        plot.MouseMove += (_, e) => Point(e.GetPosition(plot).X);
        plot.MouseLeave += (_, _) => { pointer.Visibility = Visibility.Collapsed; readout.Text = summary; };
        pointer.SetResourceReference(Shape.StrokeProperty, "IslandSecondaryInkBrush");
        Children.Add(plot);

        var dates = new Grid();
        dates.Children.Add(Caption(days == 1 ? "24h ago" : DateDisplay.Short(now.ToLocalTime().DateTime.AddDays(-days)), "IslandMutedInkBrush"));
        var end = Caption("now", "IslandMutedInkBrush");
        end.HorizontalAlignment = HorizontalAlignment.Right;
        dates.Children.Add(end);
        Children.Add(dates);
    }

    void Point(double x)
    {
        if (plot.ActualWidth <= 0 || AiLimitChart.Nearest(samples, days, now, x / plot.ActualWidth) is not { } near)
        {
            pointer.Visibility = Visibility.Collapsed;
            readout.Text = summary;
            return;
        }
        pointer.X1 = pointer.X2 = Math.Round(AiLimitChart.PositionOf(near, days, now) * plot.ActualWidth) + 0.5;
        pointer.Visibility = Visibility.Visible;
        readout.Text = AiLimitChart.PointText(near);
    }

    void Redraw()
    {
        plot.Children.Clear();
        Geometry = AiLimitChart.Build(samples, days, now, plot.ActualWidth, PlotHeight);
        if (Geometry is not { } g) return;

        foreach (double y in new[] { 0.5, PlotHeight / 2, PlotHeight - 0.5 }) Rule(0, plot.ActualWidth, y, y, "IslandChartGridBrush");
        foreach (double x in g.WeeklyResets) Rule(x, x, 0, PlotHeight, "IslandMutedInkBrush").StrokeDashArray = new DoubleCollection { 2, 3 };
        Draw(g.LongLine, LongBrush);
        Draw(g.ShortLine, ShortBrush);
        foreach (var hit in g.LimitHits) Dot(hit.X, 3, 6, "IslandNegativeBrush");
        plot.Children.Add(pointer);
    }

    Line Rule(double x1, double x2, double y1, double y2, string brush)
    {
        var line = new Line { X1 = x1, X2 = x2, Y1 = y1, Y2 = y2, StrokeThickness = 1 };
        line.SetResourceReference(Shape.StrokeProperty, brush);
        plot.Children.Add(line);
        return line;
    }

    void Draw(IReadOnlyList<IReadOnlyList<ChartPoint>> line, string brush)
    {
        foreach (var run in line)
        {
            // A single reading between two gaps has no line; without a dot it would vanish.
            if (run.Count == 1) { Dot(run[0].X, run[0].Y, 3, brush); continue; }
            var points = new PointCollection(run.Count);
            foreach (var p in run) points.Add(new System.Windows.Point(p.X, p.Y));
            points.Freeze();
            var shape = new Polyline { Points = points, StrokeThickness = 1.5, StrokeLineJoin = PenLineJoin.Round };
            shape.SetResourceReference(Shape.StrokeProperty, brush);
            plot.Children.Add(shape);
        }
    }

    void Dot(double x, double y, double size, string brush)
    {
        var dot = new Ellipse { Width = size, Height = size };
        dot.SetResourceReference(Shape.FillProperty, brush);
        Canvas.SetLeft(dot, x - size / 2);
        Canvas.SetTop(dot, y - size / 2);
        plot.Children.Add(dot);
    }

    static void AddKey(StackPanel legend, string text, string brush)
    {
        var mark = new Rectangle { Width = 10, Height = 2, RadiusX = 1, RadiusY = 1, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 4, 0) };
        mark.SetResourceReference(Shape.FillProperty, brush);
        legend.Children.Add(mark);
        var label = Caption(text, "IslandMutedInkBrush");
        label.Margin = new Thickness(0, 0, 10, 0);
        legend.Children.Add(label);
    }

    static TextBlock Caption(string text, string brush)
    {
        var block = new TextBlock { Text = text, FontSize = 10 };
        block.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return block;
    }
}
