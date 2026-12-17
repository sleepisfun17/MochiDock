using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MochiDock.Views.Cards.Hardware;

public partial class HardwareGauge : UserControl
{
    public static readonly DependencyProperty CaptionProperty = Register<string>(nameof(Caption), "");
    public static readonly DependencyProperty ValueTextProperty = Register<string>(nameof(ValueText), "");
    public static readonly DependencyProperty ValueToolTipProperty = Register<object?>(nameof(ValueToolTip), null);
    public static readonly DependencyProperty ProgressProperty = Register<double>(nameof(Progress), 0);
    public static readonly DependencyProperty ProgressBrushProperty = Register<Brush?>(nameof(ProgressBrush), null);

    public HardwareGauge() => InitializeComponent();

    public string Caption { get => (string)GetValue(CaptionProperty); set => SetValue(CaptionProperty, value); }
    public string ValueText { get => (string)GetValue(ValueTextProperty); set => SetValue(ValueTextProperty, value); }
    public object? ValueToolTip { get => GetValue(ValueToolTipProperty); set => SetValue(ValueToolTipProperty, value); }
    public double Progress { get => (double)GetValue(ProgressProperty); set => SetValue(ProgressProperty, value); }
    public Brush? ProgressBrush { get => (Brush?)GetValue(ProgressBrushProperty); set => SetValue(ProgressBrushProperty, value); }

    /// <summary>The bigger middle gauge of a page.</summary>
    public bool Large
    {
        set
        {
            Dial.Width = Dial.Height = value ? 54 : 42;
            if (!value) Dial.Height = 40;
            Ring.Width = Ring.Height = value ? 52 : 40;
            Ring.StrokeThickness = value ? 4.5 : 3.2;
        }
    }

    /// <summary>A smaller size for a gauge whose value is a word.</summary>
    public double ValueSize { set => Value.FontSize = value; }

    private static DependencyProperty Register<T>(string name, T fallback) =>
        DependencyProperty.Register(name, typeof(T), typeof(HardwareGauge), new PropertyMetadata(fallback));
}
