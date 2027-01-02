using System.Windows;
using System.Windows.Media;
using MochiDock.Core;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;
using Size = System.Windows.Size;

namespace MochiDock.Controls;

/// <summary>Compact vector wind compass dial (N/E/S/W ticks + directional arrow outside center badge) for the Weather card.</summary>
public sealed class MiniWindCompass : FrameworkElement
{
    public static readonly DependencyProperty WindProperty =
        DependencyProperty.Register(nameof(Wind), typeof(Wind), typeof(MiniWindCompass),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public Wind? Wind { get => (Wind?)GetValue(WindProperty); set => SetValue(WindProperty, value); }

    public MiniWindCompass()
    {
        Width = 28;
        Height = 28;
        SnapsToDevicePixels = true;
    }

    private Brush BrushOf(string key, Brush fallback) => TryFindResource(key) as Brush ?? fallback;

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth > 0 ? ActualWidth : Width;
        double h = ActualHeight > 0 ? ActualHeight : Height;
        double cx = w / 2.0, cy = h / 2.0;
        double r = Math.Min(w, h) / 2.0 - 1.5;
        if (r <= 4) return;

        var ringBrush = BrushOf("IslandMutedInkBrush", Brushes.Gray);
        var northBrush = BrushOf("IslandInkBrush", Brushes.White);
        var surfaceBrush = BrushOf("IslandSubCardBackgroundBrush", Brushes.Black);
        var minorPen = new Pen(ringBrush, 0.9) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        var majorPen = new Pen(northBrush, 1.3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };

        // 12 compass ticks; North (i=0) is slightly longer and brighter so orientation is immediately clear.
        for (int i = 0; i < 12; i++)
        {
            double rad = (i * 30.0 - 90.0) * Math.PI / 180.0;
            double cos = Math.Cos(rad), sin = Math.Sin(rad);
            bool north = i == 0;
            bool cardinal = i % 3 == 0;
            double len = north ? 4.2 : cardinal ? 3.2 : 2.0;
            dc.DrawLine(north ? majorPen : minorPen,
                new Point(cx + (r - len) * cos, cy + (r - len) * sin),
                new Point(cx + r * cos, cy + r * sin));
        }

        if (Wind is { } wind)
        {
            var arrowBrush = BrushOf(AirAndUv.BrushKey(Winds.Index(wind.Level)), northBrush);
            var arrowPen = new Pen(arrowBrush, 1.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };

            if (wind.From is { } from)
            {
                dc.PushTransform(new RotateTransform((from + 180) % 360, cx, cy));
                double inner = 3.2;
                double tipY = cy - r + 2.0;
                double tailY = cy + r - 3.0;
                // Tail on "from" side with small hollow origin dot
                dc.DrawLine(arrowPen, new Point(cx, cy + inner), new Point(cx, tailY - 1.5));
                dc.DrawEllipse(surfaceBrush, new Pen(arrowBrush, 1.3), new Point(cx, tailY), 2.0, 2.0);
                // Arrowhead on "to" side
                dc.DrawLine(arrowPen, new Point(cx, cy - inner), new Point(cx, tipY + 3.5));
                var head = new StreamGeometry();
                using (var ctx = head.Open())
                {
                    ctx.BeginFigure(new Point(cx, tipY), true, true);
                    ctx.LineTo(new Point(cx - 2.8, tipY + 4.8), true, false);
                    ctx.LineTo(new Point(cx + 2.8, tipY + 4.8), true, false);
                }
                head.Freeze();
                dc.DrawGeometry(arrowBrush, null, head);
                dc.Pop();
            }
            dc.DrawEllipse(arrowBrush, null, new Point(cx, cy), 1.8, 1.8);
        }
    }
}

/// <summary>Compact horizontal scale/fill bar with optional position indicator dot for Feels like, Humidity, and Pressure.</summary>
public sealed class MiniScaleBar : FrameworkElement
{
    public static readonly DependencyProperty ProgressProperty =
        DependencyProperty.Register(nameof(Progress), typeof(double), typeof(MiniScaleBar),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ModeProperty =
        DependencyProperty.Register(nameof(Mode), typeof(string), typeof(MiniScaleBar),
            new FrameworkPropertyMetadata("Fill", FrameworkPropertyMetadataOptions.AffectsRender));

    public double Progress { get => (double)GetValue(ProgressProperty); set => SetValue(ProgressProperty, value); }
    public string Mode { get => (string)GetValue(ModeProperty); set => SetValue(ModeProperty, value); }

    public MiniScaleBar()
    {
        Height = 8;
        SnapsToDevicePixels = true;
    }

    private Brush BrushOf(string key, Brush fallback) => TryFindResource(key) as Brush ?? fallback;

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        double h = ActualHeight > 0 ? ActualHeight : Height;
        if (w <= 8) return;

        double p = Math.Clamp(Progress, 0.0, 1.0);
        double barH = 4.0;
        double top = (h - barH) / 2.0;
        double radius = barH / 2.0;
        var trackBrush = BrushOf("IslandSurfaceBrush", Brushes.DarkGray);
        var accentBrush = BrushOf("IslandAccentBrush", Brushes.DeepSkyBlue);
        var inkBrush = BrushOf("IslandInkBrush", Brushes.White);
        var borderBrush = BrushOf("IslandSubCardBackgroundBrush", Brushes.Black);

        if (string.Equals(Mode, "Feels", StringComparison.OrdinalIgnoreCase))
        {
            Brush[] segs =
            [
                accentBrush,
                BrushOf("IslandPositiveBrush", Brushes.MediumSeaGreen),
                BrushOf("IslandYellowBrush", Brushes.Gold),
                BrushOf("IslandOrangeBrush", Brushes.Orange),
                BrushOf("IslandRedBrush", Brushes.IndianRed)
            ];
            double gap = 2.0;
            double segW = (w - gap * (segs.Length - 1)) / segs.Length;
            for (int i = 0; i < segs.Length; i++)
                dc.DrawRoundedRectangle(segs[i], null, new Rect(i * (segW + gap), top, Math.Max(1, segW), barH), radius, radius);

            double dotX = 3.5 + p * (w - 7.0);
            dc.DrawEllipse(inkBrush, new Pen(borderBrush, 1.0), new Point(dotX, h / 2.0), 3.2, 3.2);
        }
        else if (string.Equals(Mode, "Pressure", StringComparison.OrdinalIgnoreCase))
        {
            dc.DrawRoundedRectangle(trackBrush, null, new Rect(0, top, w, barH), radius, radius);
            double fillW = Math.Max(barH, w * p);
            dc.DrawRoundedRectangle(accentBrush, null, new Rect(0, top, fillW, barH), radius, radius);
            double dotX = 3.5 + p * (w - 7.0);
            dc.DrawEllipse(inkBrush, new Pen(borderBrush, 1.0), new Point(dotX, h / 2.0), 3.2, 3.2);
        }
        else
        {
            dc.DrawRoundedRectangle(trackBrush, null, new Rect(0, top, w, barH), radius, radius);
            if (p > 0)
                dc.DrawRoundedRectangle(accentBrush, null, new Rect(0, top, Math.Max(barH, w * p), barH), radius, radius);
        }
    }
}

/// <summary>Compact daylight sun arc with horizon line and live sun position dot.</summary>
public sealed class MiniSunArc : FrameworkElement
{
    public static readonly DependencyProperty SunriseProperty =
        DependencyProperty.Register(nameof(Sunrise), typeof(DateTime?), typeof(MiniSunArc),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SunsetProperty =
        DependencyProperty.Register(nameof(Sunset), typeof(DateTime?), typeof(MiniSunArc),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public DateTime? Sunrise { get => (DateTime?)GetValue(SunriseProperty); set => SetValue(SunriseProperty, value); }
    public DateTime? Sunset { get => (DateTime?)GetValue(SunsetProperty); set => SetValue(SunsetProperty, value); }

    public MiniSunArc()
    {
        Height = 16;
        SnapsToDevicePixels = true;
    }

    private Brush BrushOf(string key, Brush fallback) => TryFindResource(key) as Brush ?? fallback;

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        double h = ActualHeight > 0 ? ActualHeight : Height;
        if (w <= 10) return;

        double horizon = h - 3.0;
        var horizonBrush = BrushOf("IslandSubCardBorderBrush", Brushes.Gray);
        var sunBrush = BrushOf("IslandYellowBrush", Brushes.Gold);
        var mutedBrush = BrushOf("IslandMutedInkBrush", Brushes.Gray);

        dc.DrawLine(new Pen(horizonBrush, 1.0), new Point(0, horizon), new Point(w, horizon));

        double ctrlX = w / 2.0;
        double ctrlY = -h * 0.25;
        var arc = new PathGeometry([
            new PathFigure(new Point(2, horizon), [new QuadraticBezierSegment(new Point(ctrlX, ctrlY), new Point(w - 2, horizon), true)], false)
        ]);
        arc.Freeze();
        var arcPen = new Pen(sunBrush, 1.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        dc.PushOpacity(0.6);
        dc.DrawGeometry(null, arcPen, arc);
        dc.Pop();

        var (isDay, frac) = WeatherMetrics.SunArcProgress(Sunrise, Sunset, DateTime.Now);
        if (isDay)
        {
            double u = 1.0 - frac;
            double sx = u * u * 2.0 + 2.0 * u * frac * ctrlX + frac * frac * (w - 2.0);
            double sy = u * u * horizon + 2.0 * u * frac * ctrlY + frac * frac * horizon;
            dc.DrawEllipse(sunBrush, null, new Point(sx, sy), 3.0, 3.0);
        }
        else if (Sunrise.HasValue && Sunset.HasValue)
        {
            double x = frac <= 0.0 ? 3.5 : w - 3.5;
            dc.DrawEllipse(null, new Pen(mutedBrush, 1.2), new Point(x, horizon), 2.5, 2.5);
        }
    }
}
