using System.Windows;
using System.Windows.Media;
using MochiDock.Core;
using Brushes = System.Windows.Media.Brushes;
using Size = System.Windows.Size;

namespace MochiDock.Controls;

/// <summary>
/// Draws the QR code of <see cref="Text"/>. Black on white in every theme, because phone cameras read that best, and every module is a
/// whole number of screen pixels, so none is blurred. Takes no room while there is nothing to show.
/// </summary>
public sealed class QrCodeView : FrameworkElement
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(nameof(Text), typeof(string), typeof(QrCodeView),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender, (d, e) => ((QrCodeView)d)._code = QrCode.Create((string?)e.NewValue)));

    /// <summary>The largest size it may take; the real size is the nearest whole number of pixels per module below it.</summary>
    public static readonly DependencyProperty MaxSizeProperty = DependencyProperty.Register(nameof(MaxSize), typeof(double), typeof(QrCodeView),
        new FrameworkPropertyMetadata(150.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    private QrCode? _code;

    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public double MaxSize { get => (double)GetValue(MaxSizeProperty); set => SetValue(MaxSizeProperty, value); }

    private int Modules => _code is { } code ? code.Size + 2 * QrCode.QuietZone : 0;
    private double Module
    {
        get
        {
            double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            return Math.Max(1, Math.Floor(MaxSize * scale / Modules)) / scale;
        }
    }

    protected override Size MeasureOverride(Size availableSize) => _code == null ? default : new Size(Modules * Module, Modules * Module);

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi) { InvalidateMeasure(); InvalidateVisual(); }

    protected override void OnRender(DrawingContext dc)
    {
        if (_code is not { } code) return;
        double module = Module, all = Modules * module;
        dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, all, all));
        var dark = new StreamGeometry();
        using (var draw = dark.Open())
            for (int y = 0; y < code.Size; y++)
                for (int x = 0; x < code.Size; x++)
                {
                    if (!code[x, y]) continue;
                    int start = x;
                    while (x + 1 < code.Size && code[x + 1, y]) x++;
                    double left = (start + QrCode.QuietZone) * module, right = (x + 1 + QrCode.QuietZone) * module, top = (y + QrCode.QuietZone) * module;
                    draw.BeginFigure(new System.Windows.Point(left, top), true, true);
                    draw.PolyLineTo([new(right, top), new(right, top + module), new(left, top + module)], false, false);
                }
        dark.Freeze();
        RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);
        dc.DrawGeometry(Brushes.Black, null, dark);
    }
}
