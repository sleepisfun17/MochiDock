using System.Windows;
using System.Windows.Input;
using MochiDock.Models;
using MochiDock.ViewModels;
using UserControl = System.Windows.Controls.UserControl;

namespace MochiDock.Views.Cards;

public partial class EmailCardView : UserControl
{
    private readonly System.Windows.Threading.DispatcherTimer _copyFeedbackTimer = new() { Interval = TimeSpan.FromSeconds(2) };

    public EmailCardView()
    {
        InitializeComponent();
        _copyFeedbackTimer.Tick += (_, _) => { _copyFeedbackTimer.Stop(); SetCopyFeedback(false); };
        Unloaded += (_, _) => { _copyFeedbackTimer.Stop(); SetCopyFeedback(false); };
    }

    private EmailViewModel? ViewModel => (DataContext as MainViewModel)?.Email;

    private void HistoryItem_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement elem && elem.DataContext is EmailNotification notif)
        {
            ViewModel?.SelectMessage(notif);
        }
    }

    private void HistoryItem_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Space && sender is FrameworkElement elem && elem.DataContext is EmailNotification notif)
        {
            ViewModel?.SelectMessage(notif);
            e.Handled = true;
        }
    }

    private void DismissItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement elem && elem.DataContext is EmailNotification notif)
        {
            ViewModel?.DismissMessage(notif);
            e.Handled = true;
        }
    }

    private void OpenEmail_Click(object sender, RoutedEventArgs e)
    {
        ViewModel?.Open();
    }

    private void AddAsTask_Click(object sender, RoutedEventArgs e) => (DataContext as MainViewModel)?.RequestMessageTask(ViewModel?.Current);

    private void MarkRead_Click(object sender, RoutedEventArgs e)
    {
        ViewModel?.MarkCurrentRead();
    }

    private void CopyCode_Click(object sender, MouseButtonEventArgs e)
    {
        TriggerCopyCode();
    }

    private void CopyCode_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Space)
        {
            TriggerCopyCode();
            e.Handled = true;
        }
    }

    private void TriggerCopyCode()
    {
        if (ViewModel is { } viewModel)
        {
            viewModel.CopyVerificationCode();
            SetCopyFeedback(true);
            _copyFeedbackTimer.Stop();
            _copyFeedbackTimer.Start();
        }
    }

    private void SetCopyFeedback(bool copied)
    {
        CopyStatusText.Text = copied ? "✓ Copied!" : "Copy Code";
        CopyStatusText.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty,
            copied ? "IslandPositiveBrush" : "IslandAccentBrush");
    }

    private void DismissEmail_Click(object sender, RoutedEventArgs e)
    {
        ViewModel?.Dismiss();
    }

    private void EmailScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is System.Windows.Controls.ScrollViewer scroller)
        {
            scroller.ScrollToVerticalOffset(scroller.VerticalOffset - (e.Delta / 3.0));
            e.Handled = true;
        }
    }
}
