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

    private void TaskDone_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel is { FocusTask: { } task } vm) vm.ToggleTask(task);
    }
}

