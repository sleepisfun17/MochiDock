using System.Windows;
using MochiDock.ViewModels;
using Button = System.Windows.Controls.Button;
using Key = System.Windows.Input.Key;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using UserControl = System.Windows.Controls.UserControl;

namespace MochiDock.Views.Cards;

public partial class WhatsAppCardView : UserControl
{
    private WhatsAppViewModel? _subscribedVm;

    public WhatsAppCardView()
    {
        InitializeComponent();
        Loaded += (_, _) => SubscribeVm();
        Unloaded += (_, _) => UnsubscribeVm();
    }

    // The card's DataContext is the dock's view model; the card itself is driven by its WhatsApp part.
    private WhatsAppViewModel? ViewModel => (DataContext as MainViewModel)?.WhatsApp;

    private void SubscribeVm()
    {
        if (ReferenceEquals(_subscribedVm, ViewModel)) return;
        UnsubscribeVm();
        _subscribedVm = ViewModel;
        if (_subscribedVm != null) _subscribedVm.ReplySent += OnWhatsAppReplySent;
    }

    private void UnsubscribeVm()
    {
        if (_subscribedVm != null) _subscribedVm.ReplySent -= OnWhatsAppReplySent;
        _subscribedVm = null;
    }

    private void OnWhatsAppReplySent() => MessageScrollViewer?.ScrollToTop();

    private void Reaction_Click(object sender, RoutedEventArgs e) => MochiDock.Services.UiAsync.Fire(async () =>
    {
        if (sender is Button btn && ViewModel != null)
        {
            string reaction = btn.Tag as string ?? btn.Content as string ?? "";
            if (!string.IsNullOrEmpty(reaction))
            {
                await ViewModel.SendQuickReactionAsync(reaction);
            }
        }
    }, "WhatsAppCard");

    private void SendWhatsApp_Click(object sender, RoutedEventArgs e) => MochiDock.Services.UiAsync.Fire(async () =>
    {
        if (ViewModel != null) await ViewModel.SendReplyAsync();
    }, "WhatsAppCard");

    private void DismissWhatsApp_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel != null)
        {
            ViewModel.DismissMessage(ViewModel.Current);
        }
    }

    private void MuteChat_Click(object sender, RoutedEventArgs e)
    {
        ViewModel?.MuteCurrentChat();
    }

    private void AllowGroup_Click(object sender, RoutedEventArgs e) => ViewModel?.AllowCurrentGroup();

    private void ClearAllWhatsApp_Click(object sender, RoutedEventArgs e)
    {
        ViewModel?.ClearAll();
    }

    private void HistoryItem_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement elem && elem.DataContext is MochiDock.Models.WhatsAppNotification notif)
        {
            ViewModel?.SelectMessage(notif);
        }
    }

    private void HistoryItem_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Space)) return;
        if (sender is FrameworkElement elem && elem.DataContext is MochiDock.Models.WhatsAppNotification notif)
        {
            ViewModel?.SelectMessage(notif);
            e.Handled = true;
        }
    }

    private void AddAsTask_Click(object sender, RoutedEventArgs e) => (DataContext as MainViewModel)?.RequestMessageTask(ViewModel?.Current);

    private void OpenWhatsAppApp_Click(object sender, RoutedEventArgs e)
    {
        ViewModel?.LaunchApp();
    }

    private void OpenWhatsAppQR_Click(object sender, RoutedEventArgs e)
    {
        ViewModel?.OpenDashboard();
    }

    private void ReplyTextBox_PreviewKeyDown(object sender, KeyEventArgs e) => MochiDock.Services.UiAsync.Fire(async () =>
    {
        if (ViewModel == null) return;

        bool isEnter = e.Key == Key.Enter;
        bool isShift = (System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Shift) != 0;
        if (MochiDock.Core.WhatsAppReplyGracePolicy.ShouldSendOnEnter(isEnter, isShift))
        {
            e.Handled = true;
            await ViewModel.SendReplyAsync();
            return;
        }

        if (e.Key == Key.Escape && ViewModel.IsReplyGraceActive)
        {
            e.Handled = true;
            ViewModel.DismissMessage(ViewModel.Current);
        }
    }, "WhatsAppCard");

    private void Card_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e) =>
        ViewModel?.SetReplyInteraction(hovered: true);

    private void Card_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e) =>
        ViewModel?.SetReplyInteraction(hovered: false);

    private void ReplyTextBox_GotFocus(object sender, System.Windows.Input.KeyboardFocusChangedEventArgs e) =>
        ViewModel?.SetReplyInteraction(focused: true);

    private void ReplyTextBox_LostFocus(object sender, System.Windows.Input.KeyboardFocusChangedEventArgs e) =>
        ViewModel?.SetReplyInteraction(focused: false);

    private void MessageScrollViewer_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
    {
        if (sender is System.Windows.Controls.ScrollViewer scroller)
        {
            scroller.ScrollToVerticalOffset(scroller.VerticalOffset - (e.Delta / 2.0));
            e.Handled = true;
        }
    }
}
