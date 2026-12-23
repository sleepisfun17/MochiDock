using System.Windows;
using System.Windows.Input;
using MochiDock.Models;
using MochiDock.ViewModels;
using UserControl = System.Windows.Controls.UserControl;

namespace MochiDock.Views.Cards;

public partial class DiscordCardView : UserControl
{
    public DiscordCardView()
    {
        InitializeComponent();
    }

    private DiscordViewModel? ViewModel => (DataContext as MainViewModel)?.Discord;

    private void MessageScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is System.Windows.Controls.ScrollViewer scv)
        {
            scv.ScrollToVerticalOffset(scv.VerticalOffset - (e.Delta / 3.0));
            e.Handled = true;
        }
    }

    private void HistoryItem_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement elem && elem.DataContext is DiscordNotification notif)
        {
            ViewModel?.SelectMessage(notif);
        }
    }

    private void HistoryItem_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Space && sender is FrameworkElement elem && elem.DataContext is DiscordNotification notif)
        {
            ViewModel?.SelectMessage(notif);
            e.Handled = true;
        }
    }

    private void DismissItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement elem && elem.DataContext is DiscordNotification notif)
        {
            ViewModel?.DismissMessage(notif);
            e.Handled = true;
        }
    }

    private void OpenDiscord_Click(object sender, RoutedEventArgs e)
    {
        ViewModel?.Open();
    }

    private void AddAsTask_Click(object sender, RoutedEventArgs e) => (DataContext as MainViewModel)?.RequestMessageTask(ViewModel?.Current);

    private void Dismiss_Click(object sender, RoutedEventArgs e)
    {
        ViewModel?.Dismiss();
    }
}
