using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MochiDock.ViewModels;
using UserControl = System.Windows.Controls.UserControl;

namespace MochiDock.Views.Cards;

public partial class WeatherCardView : UserControl
{
    /// <summary>The dock's height for this card.</summary>
    public const double DockHeight = 356;

    private MainViewModel? ViewModel => DataContext as MainViewModel;

    public WeatherCardView()
    {
        InitializeComponent();
    }

    private void HourlyScroll_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is ScrollViewer scroller)
        {
            if (e.Delta < 0)
                scroller.LineRight();
            else
                scroller.LineLeft();
            e.Handled = true;
        }
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => MochiDock.Services.UiAsync.Fire(async () =>
    {
        if (ViewModel is { } vm && sender is System.Windows.Controls.Button button)
        {
            await MochiDock.Controls.RefreshFeedback.RunAsync(button, vm.RefreshWeatherAsync);
        }
    }, "WeatherCard");

    private void Windy_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel?.WeatherInfo is { } weather) MochiDock.Services.ShellLauncher.OpenUri(MochiDock.Core.Winds.WindyUrl(weather.Latitude, weather.Longitude));
    }

    private void ChangeCity_Click(object sender, RoutedEventArgs e) =>
        App.OpenSettings(MochiDock.Core.SettingsSections.Location);
}
