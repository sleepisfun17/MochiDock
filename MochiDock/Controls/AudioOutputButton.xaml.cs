using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace MochiDock.Controls;

/// <summary>
/// Shared audio output switcher used across Media, Controls, and the tray Control Center:
/// left-click rotates to the next device, chevron click or right-click opens the device picker menu.
/// </summary>
public partial class AudioOutputButton : System.Windows.Controls.UserControl
{
    public static readonly DependencyProperty ShowPickerButtonProperty = DependencyProperty.Register(
        nameof(ShowPickerButton), typeof(bool), typeof(AudioOutputButton), new PropertyMetadata(true));

    public static readonly DependencyProperty ButtonPaddingProperty = DependencyProperty.Register(
        nameof(ButtonPadding), typeof(Thickness), typeof(AudioOutputButton), new PropertyMetadata(new Thickness(8, 4, 8, 4)));

    public static readonly DependencyProperty LabelFontSizeProperty = DependencyProperty.Register(
        nameof(LabelFontSize), typeof(double), typeof(AudioOutputButton), new PropertyMetadata(11.0));

    public static readonly DependencyProperty PickerWidthProperty = DependencyProperty.Register(
        nameof(PickerWidth), typeof(double), typeof(AudioOutputButton), new PropertyMetadata(26.0));

    public static readonly DependencyProperty PickerHeightProperty = DependencyProperty.Register(
        nameof(PickerHeight), typeof(double), typeof(AudioOutputButton), new PropertyMetadata(24.0));

    public bool ShowPickerButton
    {
        get => (bool)GetValue(ShowPickerButtonProperty);
        set => SetValue(ShowPickerButtonProperty, value);
    }

    public Thickness ButtonPadding
    {
        get => (Thickness)GetValue(ButtonPaddingProperty);
        set => SetValue(ButtonPaddingProperty, value);
    }

    public double LabelFontSize
    {
        get => (double)GetValue(LabelFontSizeProperty);
        set => SetValue(LabelFontSizeProperty, value);
    }

    public double PickerWidth
    {
        get => (double)GetValue(PickerWidthProperty);
        set => SetValue(PickerWidthProperty, value);
    }

    public double PickerHeight
    {
        get => (double)GetValue(PickerHeightProperty);
        set => SetValue(PickerHeightProperty, value);
    }

    /// <summary>Raised when the user left-clicks the device chip to rotate outputs.</summary>
    public event RoutedEventHandler? SwitchClicked;

    /// <summary>Raised when the user clicks the chevron or right-clicks the device chip to pick an output.</summary>
    public event EventHandler<FrameworkElement>? PickerRequested;

    public AudioOutputButton()
    {
        InitializeComponent();
    }

    private void DeviceButton_Click(object sender, RoutedEventArgs e) => SwitchClicked?.Invoke(this, e);

    private void DeviceButton_RightClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        PickerRequested?.Invoke(this, DeviceButton);
    }

    private void PickerButton_Click(object sender, RoutedEventArgs e) => PickerRequested?.Invoke(this, PickerButton);
}
