using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace MochiDock.Controls;

/// <summary>
/// Attached behavior for WPF <see cref="Slider"/> controls: clicking anywhere on the track jumps to that value
/// AND immediately begins dragging the <see cref="Thumb"/> without requiring a second click on the thumb itself.
/// </summary>
public static class SliderDragAnywhere
{
    public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached(
        "Enabled",
        typeof(bool),
        typeof(SliderDragAnywhere),
        new PropertyMetadata(false, OnEnabledChanged));

    public static bool GetEnabled(DependencyObject element) => (bool)element.GetValue(EnabledProperty);
    public static void SetEnabled(DependencyObject element, bool value) => element.SetValue(EnabledProperty, value);

    private static readonly MouseButtonEventHandler MouseDownHandler = OnSliderMouseLeftButtonDown;

    private static void OnEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Slider slider) return;
        slider.RemoveHandler(UIElement.MouseLeftButtonDownEvent, MouseDownHandler);
        if (e.NewValue is true)
            slider.AddHandler(UIElement.MouseLeftButtonDownEvent, MouseDownHandler, handledEventsToo: true);
    }

    private static void OnSliderMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Slider slider || !slider.IsEnabled || e.ChangedButton != MouseButton.Left) return;
        if (e.OriginalSource is DependencyObject src && IsInsideThumb(src, slider)) return;
        if (slider.Template?.FindName("PART_Track", slider) is not Track { Thumb: { } thumb } track) return;
        if (thumb.IsDragging) return;

        double raw = track.ValueFromPoint(e.GetPosition(track));
        if (!double.IsFinite(raw)) return;

        double value = ClampAndSnap(slider, raw);
        slider.SetCurrentValue(RangeBase.ValueProperty, value);
        slider.UpdateLayout();

        // Cancel any RepeatButton capture so its repeat timer does not fight the thumb drag.
        if (Mouse.Captured is RepeatButton rb)
            rb.ReleaseMouseCapture();

        var forwarded = new MouseButtonEventArgs(e.MouseDevice, e.Timestamp, MouseButton.Left)
        {
            RoutedEvent = UIElement.MouseLeftButtonDownEvent,
            Source = thumb,
        };
        thumb.RaiseEvent(forwarded);
        e.Handled = true;
    }

    internal static double ClampAndSnap(Slider slider, double value)
    {
        double clamped = Math.Clamp(value, slider.Minimum, slider.Maximum);
        if (slider.IsSnapToTickEnabled && slider.TickFrequency > 0)
        {
            double step = slider.TickFrequency;
            double snapped = slider.Minimum + Math.Round((clamped - slider.Minimum) / step) * step;
            clamped = Math.Clamp(snapped, slider.Minimum, slider.Maximum);
        }
        return clamped;
    }

    private static bool IsInsideThumb(DependencyObject? node, DependencyObject stopAt)
    {
        while (node != null && !ReferenceEquals(node, stopAt))
        {
            if (node is Thumb) return true;
            node = VisualTreeHelper.GetParent(node);
        }
        return false;
    }
}
