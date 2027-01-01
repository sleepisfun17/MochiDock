using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using MochiDock.Core;

namespace MochiDock.Controls;

/// <summary>An arrow that points where the wind blows to, and a text beside it, both in the color of the wind's level.
/// Gone while there is no text. Give it a <see cref="Wind"/> for its numbers, or an <see cref="Outlook"/> for the sentence.</summary>
public sealed class WindReadout : Grid
{
    public static readonly DependencyProperty WindProperty = DependencyProperty.Register(nameof(Wind), typeof(Wind), typeof(WindReadout), new(null, Changed));
    public static readonly DependencyProperty OutlookProperty = DependencyProperty.Register(nameof(Outlook), typeof(WindOutlook), typeof(WindReadout), new(null, Changed));
    public static readonly DependencyProperty ShowGustsProperty = DependencyProperty.Register(nameof(ShowGusts), typeof(bool), typeof(WindReadout), new(false, Changed));

    private readonly Path _arrow;
    private readonly Viewbox _arrowBox;
    private readonly RotateTransform _turn = new(0, 12, 12);
    private readonly TextBlock _text = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _gusts = new() { VerticalAlignment = VerticalAlignment.Center };

    public Wind? Wind { get => (Wind?)GetValue(WindProperty); set => SetValue(WindProperty, value); }
    public WindOutlook? Outlook { get => (WindOutlook?)GetValue(OutlookProperty); set => SetValue(OutlookProperty, value); }
    public bool ShowGusts { get => (bool)GetValue(ShowGustsProperty); set => SetValue(ShowGustsProperty, value); }

    public WindReadout()
    {
        ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        _arrow = new Path
        {
            Data = Geometry.Parse("M12,20 V5 M6,11 L12,5 L18,11"), StrokeThickness = 3, Width = 24, Height = 24,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, RenderTransform = _turn
        };
        _arrowBox = new Viewbox { Child = _arrow, Width = 11, Height = 11, Margin = new Thickness(0, 0, 3, 0), VerticalAlignment = VerticalAlignment.Center };
        _text.SetResourceReference(StyleProperty, "CardSectionLabel");
        _gusts.SetResourceReference(StyleProperty, "CardCaptionText");
        _gusts.SetResourceReference(TextBlock.ForegroundProperty, "IslandMutedInkBrush");
        SetColumn(_text, 1);
        SetColumn(_gusts, 2);
        Children.Add(_arrowBox);
        Children.Add(_text);
        Children.Add(_gusts);
        Show();
    }

    private static void Changed(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((WindReadout)d).Show();

    private void Show()
    {
        var (text, tip, level, from) = Outlook is { } o ? (o.Text, o.ToolTip, o.Level, o.From)
            : Wind is { } w ? (w.SpeedText, w.Text, w.Level, w.From) : ("", "", WindLevel.Light, (int?)null);
        Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        _text.Text = text;
        _gusts.Text = ShowGusts && Outlook is null ? Wind?.GustText ?? "" : "";
        ToolTip = tip.Length == 0 ? null : tip;
        System.Windows.Automation.AutomationProperties.SetName(this, tip);
        _arrowBox.Visibility = from is null ? Visibility.Collapsed : Visibility.Visible;
        _turn.Angle = ((from ?? 0) + 180) % 360;
        string brush = AirAndUv.BrushKey(Winds.Index(level));
        _text.SetResourceReference(TextBlock.ForegroundProperty, brush);
        _arrow.SetResourceReference(Shape.StrokeProperty, brush);
    }
}
