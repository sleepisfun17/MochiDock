using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MochiDock.Core;

namespace MochiDock.Controls;

/// <summary>Mouse wheel for a scrolling list of sliders: point at a slider to change it, anywhere else to scroll (<see cref="ListWheelPolicy"/>).</summary>
public static class ListSliderWheel
{
    public static void Attach(ScrollViewer list, Func<double> step)
    {
        var policy = new ListWheelPolicy();
        list.PreviewMouseWheel += (_, e) =>
        {
            var slider = SliderAt(e.OriginalSource as DependencyObject, list);
            var point = e.GetPosition(list);
            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            if (e.Delta == 0 || !policy.ChangesSlider(slider is { IsEnabled: true }, list.ScrollableHeight > 0.5, shift, point.X, point.Y, Environment.TickCount64))
                return;
            slider!.Value = Math.Clamp(slider.Value + (e.Delta > 0 ? step() : -step()), slider.Minimum, slider.Maximum);
            e.Handled = true;
        };
    }

    private static Slider? SliderAt(DependencyObject? node, DependencyObject list)
    {
        while (node != null && !ReferenceEquals(node, list))
        {
            if (node is Slider slider) return slider;
            node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);
        }
        return null;
    }
}
