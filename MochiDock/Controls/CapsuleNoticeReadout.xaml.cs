using System.Globalization;
using System.Windows;
using System.Windows.Media;
using MochiDock.ViewModels;

namespace MochiDock.Controls;

public partial class CapsuleNoticeReadout : System.Windows.Controls.UserControl
{
    public CapsuleNoticeReadout() => InitializeComponent();

    public double MeasureCapsuleWidth()
    {
        var vm = DataContext as MainViewModel;
        var text = new FormattedText(vm?.HardwareNoticeText ?? "", CultureInfo.CurrentUICulture, NoticeLabel.FlowDirection,
            new Typeface(NoticeLabel.FontFamily, NoticeLabel.FontStyle, NoticeLabel.FontWeight, NoticeLabel.FontStretch),
            NoticeLabel.FontSize, NoticeLabel.Foreground, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        double buttonsWidth = vm?.HasMeetingReminderJoinLink == true
            ? MeetingReminderJoinButton.Width + MeetingReminderJoinButton.Margin.Left
            : vm?.HasTaskReminderActions == true
                ? TaskReminderDoneButton.Width + TaskReminderDoneButton.Margin.Left + TaskReminderLaterButton.Width + TaskReminderLaterButton.Margin.Left
                : 0;
        // Room for the notice padding, mascot, end spacing and chrome.
        return Math.Clamp(Math.Ceiling(text.WidthIncludingTrailingWhitespace + 96 + buttonsWidth), 240, vm?.HasTaskReminderActions == true ? 500 : 440);
    }

    private void OpenNotice_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        (DataContext as MainViewModel)?.OpenHardwareNotice();
    }

    private void TaskDone_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        (DataContext as MainViewModel)?.CompleteReminderTask();
    }

    private void TaskLater_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        (DataContext as MainViewModel)?.PostponeReminderTask();
    }

    private void JoinMeeting_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        (DataContext as MainViewModel)?.JoinMeetingReminder();
    }
}
