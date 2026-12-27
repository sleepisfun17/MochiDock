using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using MochiDock.Helpers;

namespace MochiDock.Controls;

/// <summary>The logos of up to three AI tools, each a little over the one before. While <see cref="IsPulsing"/> it breathes gently, but not when nobody sees it.</summary>
public sealed class AgentIconStack : FrameworkElement
{
    public const double IconSize = 15;
    private const double Ring = 2, Step = 13;

    public static readonly DependencyProperty ProviderIdsProperty = DependencyProperty.Register(nameof(ProviderIds), typeof(IReadOnlyList<string>), typeof(AgentIconStack),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty IsPulsingProperty = DependencyProperty.Register(nameof(IsPulsing), typeof(bool), typeof(AgentIconStack),
        new PropertyMetadata(false, (d, _) => ((AgentIconStack)d).UpdatePulse()));
    /// <summary>The surface behind it: the ring that separates two logos.</summary>
    public static readonly DependencyProperty SurfaceProperty = DependencyProperty.Register(nameof(Surface), typeof(System.Windows.Media.Brush), typeof(AgentIconStack),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    /// <summary>For a logo without a brand color.</summary>
    public static readonly DependencyProperty InkProperty = DependencyProperty.Register(nameof(Ink), typeof(System.Windows.Media.Brush), typeof(AgentIconStack),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<string>? ProviderIds { get => (IReadOnlyList<string>?)GetValue(ProviderIdsProperty); set => SetValue(ProviderIdsProperty, value); }
    public bool IsPulsing { get => (bool)GetValue(IsPulsingProperty); set => SetValue(IsPulsingProperty, value); }
    public System.Windows.Media.Brush? Surface { get => (System.Windows.Media.Brush?)GetValue(SurfaceProperty); set => SetValue(SurfaceProperty, value); }
    public System.Windows.Media.Brush? Ink { get => (System.Windows.Media.Brush?)GetValue(InkProperty); set => SetValue(InkProperty, value); }

    public AgentIconStack()
    {
        IsHitTestVisible = false;
        Loaded += (_, _) => { MotionPause.IsRunningChanged -= OnMotionPauseChanged; MotionPause.IsRunningChanged += OnMotionPauseChanged; UpdatePulse(); };
        Unloaded += (_, _) => { MotionPause.IsRunningChanged -= OnMotionPauseChanged; BeginAnimation(OpacityProperty, null); };
        IsVisibleChanged += (_, _) => UpdatePulse();
    }

    public static double WidthOf(int icons) => icons <= 0 ? 0 : IconSize + Step * (icons - 1);

    private void OnMotionPauseChanged(object? sender, EventArgs e) => UpdatePulse();

    private void UpdatePulse() => BeginAnimation(OpacityProperty, IsPulsing && IsVisible && MotionPause.IsRunning && MotionTokens.AnimationsEnabled
        ? MotionTokens.Endless(new DoubleAnimation(1, 0.55, TimeSpan.FromSeconds(1.2)) { AutoReverse = true, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } })
        : null);

    protected override System.Windows.Size MeasureOverride(System.Windows.Size availableSize) => new(WidthOf(ProviderIds?.Count ?? 0), IconSize);

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (ProviderIds is not { } ids) return;
        double radius = IconSize / 2;
        // The first one is the most urgent: drawn last, on top.
        for (int i = ids.Count - 1; i >= 0; i--)
        {
            if (AiProviderIcons.Get(ids[i]) is not { } logo) continue;
            double left = i * Step;
            if (ids.Count > 1) drawingContext.DrawEllipse(Surface, null, new System.Windows.Point(left + radius, radius), radius + Ring, radius + Ring);
            var brush = logo.HexColor.Length > 0 ? BrandBrush(logo.HexColor) : Ink;
            drawingContext.PushTransform(new MatrixTransform(IconSize / 24, 0, 0, IconSize / 24, left, 0));
            drawingContext.DrawGeometry(brush, null, Geometry.Parse(logo.Path));
            drawingContext.Pop();
        }
    }

    private static SolidColorBrush BrandBrush(string hex)
    {
        var brush = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }
}
