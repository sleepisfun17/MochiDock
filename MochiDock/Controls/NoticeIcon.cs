using System.Windows;
using System.Windows.Media;
using MochiDock.Core;
using MochiDock.Helpers;

namespace MochiDock.Controls;

/// <summary>The icon of a capsule notice: a line drawing for its kind, or the logo of the AI tool it is about, in the color of its tone.</summary>
public sealed class NoticeIcon : FrameworkElement
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(nameof(Kind), typeof(CapsuleNoticeKind), typeof(NoticeIcon),
        new FrameworkPropertyMetadata(CapsuleNoticeKind.None, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ProviderIdProperty = DependencyProperty.Register(nameof(ProviderId), typeof(string), typeof(NoticeIcon),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty BrushProperty = DependencyProperty.Register(nameof(Brush), typeof(System.Windows.Media.Brush), typeof(NoticeIcon),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public CapsuleNoticeKind Kind { get => (CapsuleNoticeKind)GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public string ProviderId { get => (string)GetValue(ProviderIdProperty); set => SetValue(ProviderIdProperty, value); }
    public System.Windows.Media.Brush? Brush { get => (System.Windows.Media.Brush?)GetValue(BrushProperty); set => SetValue(BrushProperty, value); }

    /// <summary>Drawn on a 24 × 24 grid with a line of 2.</summary>
    internal static string Shape(CapsuleNoticeKind kind) => kind switch
    {
        CapsuleNoticeKind.AiUsage => "M12,3 V6 M6,7 H18 A2,2 0 0 1 20,9 V17 A2,2 0 0 1 18,19 H6 A2,2 0 0 1 4,17 V9 A2,2 0 0 1 6,7 Z M9,12 V14 M15,12 V14",
        CapsuleNoticeKind.Agenda => "M5,6 H19 V20 H5 Z M5,11 H19 M9,3 V7 M15,3 V7",
        CapsuleNoticeKind.GameStats => "M7,4 H17 V10 A5,5 0 0 1 7,10 Z M7,6 H4 A3,4 0 0 0 7,10 M17,6 H20 A3,4 0 0 1 17,10 M12,15 V20 M8,20 H16",
        CapsuleNoticeKind.DeviceBattery => "M3,8 H18 V16 H3 Z M21,11 V13 M6.5,11 V13",
        CapsuleNoticeKind.Weather => "M7,16 A4,4 0 0 1 7,8 A5.5,5.5 0 0 1 17.5,9 A3.5,3.5 0 0 1 17,16 Z M9,19 L8,21 M13,19 L12,21 M17,19 L16,21",
        CapsuleNoticeKind.Update => "M12,20 V8 M7,12.5 L12,7.5 L17,12.5 M5,3.5 H19",
        CapsuleNoticeKind.Welcome => "M12,4 L14.3,9.3 L20,10 L15.8,13.8 L17,19.5 L12,16.6 L7,19.5 L8.2,13.8 L4,10 L9.7,9.3 Z",
        CapsuleNoticeKind.Download => "M12,4 V15 M7,10.5 L12,15.5 L17,10.5 M5,20 H19",
        CapsuleNoticeKind.WeekReview => "M5,20 V13 M12,20 V5 M19,20 V9",
        CapsuleNoticeKind.Fasting => "M19.5,14.5 A8,8 0 1 1 9.5,4.5 A6.5,6.5 0 0 0 19.5,14.5 Z",
        CapsuleNoticeKind.Network => "M3.5,9.5 A12.5,12.5 0 0 1 20.5,9.5 M7,13.5 A7.5,7.5 0 0 1 17,13.5 M12,18 V18.1",
        CapsuleNoticeKind.Timer => "M12,6 A7.5,7.5 0 1 1 11.99,6 Z M12,10 V13.5 L14.5,15 M10,3 H14",
        CapsuleNoticeKind.FxRate => "M4,17 L10,11 L14,15 L20,8 M15,8 H20 V13",
        CapsuleNoticeKind.LowDisk => "M4,14 H20 V19 H4 Z M4,14 L7,6 H17 L20,14 M16.5,16.5 H17",
        CapsuleNoticeKind.PhoneText => "M7,3 H17 V21 H7 Z M11,18 H13",
        CapsuleNoticeKind.Habit => "M12,4 A8,8 0 1 1 11.99,4 Z M8.5,12 L11,14.5 L15.5,9.5",
        // Stats: a chip.
        _ => "M7,7 H17 V17 H7 Z M10,3.5 V7 M14,3.5 V7 M10,17 V20.5 M14,17 V20.5 M3.5,10 H7 M3.5,14 H7 M17,10 H20.5 M17,14 H20.5",
    };

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (Brush is not { } brush || ActualWidth <= 0) return;
        drawingContext.PushTransform(new ScaleTransform(ActualWidth / 24, ActualHeight / 24));
        if (AiProviderIcons.Get(ProviderId) is { } logo)
        {
            drawingContext.DrawGeometry(brush, null, Geometry.Parse(logo.Path));
        }
        else
        {
            var pen = new System.Windows.Media.Pen(brush, 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            drawingContext.DrawGeometry(null, pen, Geometry.Parse(Shape(Kind)));
        }
        drawingContext.Pop();
    }
}
