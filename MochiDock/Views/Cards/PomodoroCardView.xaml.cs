using System.Windows;
using MochiDock.ViewModels;
using UserControl = System.Windows.Controls.UserControl;

namespace MochiDock.Views.Cards;

public partial class PomodoroCardView : UserControl
{
    public PomodoroCardView()
    {
        InitializeComponent();
    }

    private MainViewModel? ViewModel => DataContext as MainViewModel;

    private void TogglePlay_Click(object sender, RoutedEventArgs e)
    {
        ViewModel?.TogglePomodoro();
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        ViewModel?.ResetPomodoro();
    }

    private void Focus_Click(object sender, RoutedEventArgs e) { if (ViewModel is { } vm) vm.StartPomodoro(vm.FocusMinutes); }
    private void LongFocus_Click(object sender, RoutedEventArgs e) { if (ViewModel is { } vm) vm.StartPomodoro(vm.LongFocusMinutes); }
    private void Break_Click(object sender, RoutedEventArgs e) { if (ViewModel is { } vm) vm.StartPomodoroBreak(vm.FocusBreakMinutes); }

    private void StartTimer_Click(object sender, RoutedEventArgs e) => StartTimer();

    private void TimerBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter) { StartTimer(); e.Handled = true; }
        else if (e.Key == System.Windows.Input.Key.Escape && TimerBox.Text.Length > 0) { TimerBox.Clear(); e.Handled = true; }
    }

    private void TimerBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => ShowTimerProblem(null);

    private void StartTimer()
    {
        if (ViewModel is not { } vm) return;
        string? problem = vm.StartTimer(TimerBox.Text);
        if (problem == null) TimerBox.Clear();
        ShowTimerProblem(problem);
    }

    private void ShowTimerProblem(string? problem)
    {
        if (TimerProblem == null) return;
        TimerProblem.Text = problem ?? "";
        TimerProblem.Visibility = problem == null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void RemoveTimer_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: QuickTimerRow row }) ViewModel?.RemoveTimer(row);
    }

    private void TaskDone_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel is { FocusTask: { } task } vm) vm.ToggleTask(task);
    }
}

