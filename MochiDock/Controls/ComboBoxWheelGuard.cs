using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MochiDock.Controls;

/// <summary>
/// Attached behavior for WPF <see cref="ComboBox"/> controls: when the dropdown is closed, mouse-wheel scrolling
/// forwards to the nearest scrollable ancestor instead of silently cycling the selected setting.
/// </summary>
public static class ComboBoxWheelGuard
{
    public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached(
        "Enabled",
        typeof(bool),
        typeof(ComboBoxWheelGuard),
        new PropertyMetadata(false, OnEnabledChanged));

    public static bool GetEnabled(DependencyObject element) => (bool)element.GetValue(EnabledProperty);
    public static void SetEnabled(DependencyObject element, bool value) => element.SetValue(EnabledProperty, value);

    private static readonly MouseWheelEventHandler PreviewWheelHandler = OnComboBoxPreviewMouseWheel;

    private static void OnEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not System.Windows.Controls.ComboBox combo) return;
        combo.RemoveHandler(UIElement.PreviewMouseWheelEvent, PreviewWheelHandler);
        if (e.NewValue is true)
            combo.AddHandler(UIElement.PreviewMouseWheelEvent, PreviewWheelHandler);
    }

    private static void OnComboBoxPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is not System.Windows.Controls.ComboBox combo || combo.IsDropDownOpen) return;

        e.Handled = true;
        if (VisualTreeHelper.GetParent(combo) is UIElement parent)
        {
            var forwarded = new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
            {
                RoutedEvent = UIElement.MouseWheelEvent,
                Source = combo,
            };
            parent.RaiseEvent(forwarded);
        }
    }
}
