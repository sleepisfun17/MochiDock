using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Panel = System.Windows.Controls.Panel;

namespace MochiDock.Controls;

/// <summary>
/// First-load stagger entrance for short lists (capped at 8 items, 35 ms step, 180 ms fade + 6 DIP Y slide).
/// Skips immediately when <see cref="MotionTokens.AnimationsEnabled"/> is false.
/// </summary>
public static class StaggerMotion
{
    public const int MaxItems = 8;
    public const int StepMs = 35;
    public const double SlideDip = 6.0;

    public static readonly DependencyProperty EnabledProperty =
        DependencyProperty.RegisterAttached("Enabled", typeof(bool), typeof(StaggerMotion),
            new PropertyMetadata(false, OnEnabledChanged));

    public static bool GetEnabled(DependencyObject obj) => (bool)obj.GetValue(EnabledProperty);
    public static void SetEnabled(DependencyObject obj, bool value) => obj.SetValue(EnabledProperty, value);

    private static readonly DependencyProperty HasPlayedProperty =
        DependencyProperty.RegisterAttached("HasPlayed", typeof(bool), typeof(StaggerMotion), new PropertyMetadata(false));

    private static void OnEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Panel panel) return;
        panel.Loaded -= OnPanelLoaded;
        if ((bool)e.NewValue) panel.Loaded += OnPanelLoaded;
    }

    private static void OnPanelLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not Panel panel) return;
        panel.Loaded -= OnPanelLoaded;
        if ((bool)panel.GetValue(HasPlayedProperty) || !MotionTokens.AnimationsEnabled) return;
        panel.SetValue(HasPlayedProperty, true);

        int index = 0;
        foreach (UIElement child in panel.Children)
        {
            if (child.Visibility != Visibility.Visible) continue;
            if (index >= MaxItems) break;

            var delay = TimeSpan.FromMilliseconds(index * StepMs);
            var shift = new TranslateTransform(0, SlideDip);
            child.RenderTransform = shift;
            child.Opacity = 0;

            var fade = new DoubleAnimation(0, 1, MotionTokens.ReflowDuration)
            {
                BeginTime = delay,
                EasingFunction = MotionTokens.EaseOut,
            };
            fade.Completed += (_, _) =>
            {
                child.BeginAnimation(UIElement.OpacityProperty, null);
                child.Opacity = 1;
            };
            child.BeginAnimation(UIElement.OpacityProperty, fade);

            var slide = new DoubleAnimation(SlideDip, 0, MotionTokens.ReflowDuration)
            {
                BeginTime = delay,
                EasingFunction = MotionTokens.EaseOut,
            };
            slide.Completed += (_, _) =>
            {
                shift.BeginAnimation(TranslateTransform.YProperty, null);
                shift.Y = 0;
            };
            shift.BeginAnimation(TranslateTransform.YProperty, slide);
            index++;
        }
    }
}
