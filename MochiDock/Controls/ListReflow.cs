using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Panel = System.Windows.Controls.Panel;

namespace MochiDock.Controls;

/// <summary>
/// Reusable FLIP (First-Last-Invert-Play) vertical reflow helper for panels whose children are rebuilt or removed.
/// </summary>
public sealed class ListReflow
{
    private readonly Panel _panel;
    private readonly Func<FrameworkElement, object?> _keySelector;
    private readonly Dictionary<object, double> _captured = new();
    private bool _pending;

    public ListReflow(Panel panel, Func<FrameworkElement, object?> keySelector)
    {
        _panel = panel;
        _keySelector = keySelector;
    }

    /// <summary>Records current vertical offsets of visible children before a rebuild or removal.</summary>
    public void Capture()
    {
        if (_pending) return;
        _captured.Clear();
        foreach (var child in _panel.Children.OfType<FrameworkElement>())
        {
            if (child.ActualHeight > 0 && _keySelector(child) is { } key)
                _captured[key] = VisualTreeHelper.GetOffset(child).Y;
        }
    }

    /// <summary>Slides children from their captured positions to their new layout positions.</summary>
    public void Animate()
    {
        if (_pending || _captured.Count == 0 || !MotionTokens.AnimationsEnabled) return;
        _pending = true;
        _panel.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            _pending = false;
            _panel.UpdateLayout();
            foreach (var child in _panel.Children.OfType<FrameworkElement>())
            {
                if (_keySelector(child) is not { } key || !_captured.TryGetValue(key, out double oldY)) continue;
                double delta = oldY - VisualTreeHelper.GetOffset(child).Y;
                if (Math.Abs(delta) < 0.5) continue;
                var shift = new TranslateTransform(0, delta);
                child.RenderTransform = shift;
                shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(delta, 0, MotionTokens.ReflowDuration)
                {
                    EasingFunction = MotionTokens.EaseOut,
                });
            }
        });
    }
}
