using System.Windows;
using System.Windows.Input;
using MochiDock.ViewModels;

namespace MochiDock.Views.Cards.Hardware;

internal static class HardwareModuleHelpers
{
    public static void ToggleChartSpan(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: MainViewModel vm })
            vm.ToggleStatsChartSpan();
        e.Handled = true;
    }

    public static void HandleChartSpanKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Space && sender is FrameworkElement { DataContext: MainViewModel vm })
        {
            vm.ToggleStatsChartSpan();
            e.Handled = true;
        }
    }
}
