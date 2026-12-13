using System.Windows;
using System.Windows.Controls;
using MochiDock.ViewModels;

namespace MochiDock.Views.Cards.Hardware;

public partial class GamesModuleView : Grid
{
    public GamesModuleView() => InitializeComponent();

    private void NotAGame_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm)
            vm.MarkCurrentGameAsNotGame();
    }

    private async void RiotLaunch_Click(object sender, System.Windows.RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string tag } button || !System.Enum.TryParse(tag, out MochiDock.Core.RiotGame game)) return;
        button.IsEnabled = false;
        try
        {
            var problem = await MochiDock.Services.RiotAccountService.Instance.LaunchAsync(game);
            if (problem.Length > 0) System.Windows.MessageBox.Show(problem, "MochiDock", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
        }
        finally { button.IsEnabled = true; }
    }
}
