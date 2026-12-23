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
        if (vm?.HasHardwareNoticeProgress == true) return ProgressWidth;   // the speed and time left change every second; the capsule should not
        double textWidth = Math.Max(MeasureText(NoticeLabel, vm?.HardwareNoticeTitle), MeasureText(NoticeDetailLabel, vm?.HardwareNoticeDetail));
        double buttonsWidth = vm?.HasMeetingReminderJoinLink == true
            ? MeetingReminderJoinButton.Width + MeetingReminderJoinButton.Margin.Left
            : vm?.HasTaskReminderActions == true
                ? TaskReminderDoneButton.Width + TaskReminderDoneButton.Margin.Left + TaskReminderLaterButton.Width + TaskReminderLaterButton.Margin.Left
                : 0;
        // Room for the mascot, the icon, end spacing and chrome.
        return Math.Clamp(Math.Ceiling(textWidth + 98 + buttonsWidth), 240, vm?.HasTaskReminderActions == true ? 500 : 440);
    }

    private const double ProgressWidth = 300;

    private double MeasureText(System.Windows.Controls.TextBlock label, string? text) =>
        new FormattedText(text ?? "", CultureInfo.CurrentUICulture, label.FlowDirection,
            new Typeface(label.FontFamily, label.FontStyle, label.FontWeight, label.FontStretch),
            label.FontSize, System.Windows.Media.Brushes.Black, VisualTreeHelper.GetDpi(this).PixelsPerDip).WidthIncludingTrailingWhitespace;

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
