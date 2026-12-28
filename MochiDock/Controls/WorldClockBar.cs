using System.Windows;
using System.Windows.Media;
using MochiDock.Core;

namespace MochiDock.Controls;

/// <summary>A row of hours of the world clock: work in green, awake and asleep in two strengths of the text color, and a line where the date changes.</summary>
public sealed class WorldClockBar : FrameworkElement
{
    private const double CellGap = 1.5, Overhang = 4;

    // The theme's own brushes, so another theme repaints the bar.
    public static readonly DependencyProperty InkProperty = Brush(nameof(Ink));
    public static readonly DependencyProperty WorkProperty = Brush(nameof(Work));
    public static readonly DependencyProperty HoursProperty = DependencyProperty.Register(nameof(Hours), typeof(IReadOnlyList<WorldClockHour>), typeof(WorldClockBar), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty MidnightProperty = DependencyProperty.Register(nameof(Midnight), typeof(double?), typeof(WorldClockBar), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private static DependencyProperty Brush(string name) =>
        DependencyProperty.Register(name, typeof(System.Windows.Media.Brush), typeof(WorldClockBar), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public WorldClockBar()
    {
        SetResourceReference(InkProperty, "IslandInkBrush");
        SetResourceReference(WorkProperty, "IslandPositiveBrush");
    }

    public System.Windows.Media.Brush? Ink { get => (System.Windows.Media.Brush?)GetValue(InkProperty); set => SetValue(InkProperty, value); }
    public System.Windows.Media.Brush? Work { get => (System.Windows.Media.Brush?)GetValue(WorkProperty); set => SetValue(WorkProperty, value); }
    public IReadOnlyList<WorldClockHour>? Hours { get => (IReadOnlyList<WorldClockHour>?)GetValue(HoursProperty); set => SetValue(HoursProperty, value); }
    /// <summary>Where the date changes, as a part of the width.</summary>
    public double? Midnight { get => (double?)GetValue(MidnightProperty); set => SetValue(MidnightProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        if (Hours is not { Count: > 0 } hours) return;
        double cell = ActualWidth / hours.Count, gap = hours.Count > 1 ? CellGap : 0;
        for (int i = 0; i < hours.Count; i++)
        {
            dc.PushOpacity(hours[i] switch { WorldClockHour.Work => 0.75, WorldClockHour.Awake => 0.26, _ => 0.08 });
            dc.DrawRoundedRectangle(hours[i] == WorldClockHour.Work ? Work : Ink, null, new Rect(i * cell + gap / 2, 0, Math.Max(0, cell - gap), ActualHeight), 3, 3);
            dc.Pop();
        }
        if (Midnight is not { } part) return;
        dc.PushOpacity(0.6);
        dc.DrawRectangle(Ink, null, new Rect(part * ActualWidth - 0.75, -Overhang, 1.5, ActualHeight + 2 * Overhang));
        dc.Pop();
    }
}
