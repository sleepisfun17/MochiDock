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
        if (TimerProblem == null || Presets == null) return;
        TimerProblem.Text = problem ?? "";
        TimerProblem.Visibility = problem == null ? Visibility.Collapsed : Visibility.Visible;
        Presets.Visibility = problem == null ? Visibility.Visible : Visibility.Collapsed;   // no room for both
    }

    private void Preset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: TimerPreset preset }) ShowTimerProblem(ViewModel?.StartTimer(preset));
    }

    private void Preset_RightClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: TimerPreset preset }) return;
        ViewModel?.RemoveTimerPreset(preset);
        e.Handled = true;
    }

    private void AddMinute_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: QuickTimerRow row }) ViewModel?.AddTimerMinute(row);
    }

    private void RestartTimer_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: QuickTimerRow row }) ViewModel?.RestartTimer(row);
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

