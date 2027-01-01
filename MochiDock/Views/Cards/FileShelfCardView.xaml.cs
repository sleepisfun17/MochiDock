using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using MochiDock.Models;
using MochiDock.ViewModels;
using DragDropEffects = System.Windows.DragDropEffects;
using DragEventArgs = System.Windows.DragEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using UserControl = System.Windows.Controls.UserControl;

namespace MochiDock.Views.Cards;

public partial class FileShelfCardView : UserControl
{
    public FileShelfCardView()
    {
        InitializeComponent();
    }

    private MainViewModel? ViewModel => DataContext as MainViewModel;

    private void FileShelf_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
        e.Handled = true;
    }

    private void FileShelf_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
        {
            var files = (string[])e.Data.GetData(System.Windows.DataFormats.FileDrop);
            if (files != null && ViewModel != null)
            {
                ViewModel.AddShelfFiles(files);
            }
        }
        e.Handled = true;
    }

    private System.Windows.Point? _pressed;

    // A press on one of the row's buttons does not get here, so it never starts a drag.
    private void ShelfItem_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _pressed = e.ClickCount == 1 ? e.GetPosition(this) : null;
        if (e.ClickCount == 2) OpenFile_Click(sender, e);
    }

    private void ShelfItem_MouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) { _pressed = null; return; }
        if (_pressed is not { } start || sender is not FrameworkElement { DataContext: ShelfFileItem item } row) return;
        var moved = e.GetPosition(this) - start;
        if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        _pressed = null;
        if (!File.Exists(item.FilePath)) return;
        WhileDockStaysOpen(() =>
        {
            var done = MochiDock.Services.SafeDrag.Start(row, new System.Windows.DataObject(System.Windows.DataFormats.FileDrop, new[] { item.FilePath }), DragDropEffects.Copy);
            ViewModel?.ShowShelfNotice(done == null ? "Windows refused the drag" : "");
        });
    }

    private void AddFiles_Click(object sender, RoutedEventArgs e) => WhileDockStaysOpen(() =>
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Title = "Add files to the shelf" };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) ViewModel?.AddShelfFiles(dialog.FileNames);
    });

    // The pointer leaves the dock in the middle of these; it closes afterward as usual.
    private void WhileDockStaysOpen(Action action)
    {
        var vm = ViewModel;
        if (vm != null) vm.IsDraggingInDock = true;
        try { action(); }
        finally
        {
            if (vm != null)
            {
                vm.IsDraggingInDock = false;
                vm.IsAutoCollapseDeferred = !(Window.GetWindow(this)?.IsMouseOver ?? IsMouseOver);
            }
        }
    }

    private void OpenFile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is ShelfFileItem item)
        {
            MochiDock.Services.ShellLauncher.RevealFile(item.FilePath);
        }
    }

    private void RemoveFile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is ShelfFileItem item)
        {
            ViewModel?.RemoveShelfFile(item);
        }
    }

    private void ShareFile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ShelfFileItem item }) ViewModel?.ShareShelfFile(item, !item.IsShared);
    }

    private void ClearShelf_Click(object sender, RoutedEventArgs e)
    {
        ViewModel?.ClearShelfFiles();
    }

    private void TogglePhoneDrop_Click(object sender, RoutedEventArgs e) => MochiDock.Services.UiAsync.Fire(async () =>
    {
        try { if (ViewModel != null) await ViewModel.StartPhoneDropServerAsync(); }
        catch (Exception ex) { MochiDock.Views.MochiDialog.Notify("Phone drop could not start", ex.Message); }
    }, "FileShelf");
    private void StopPhoneDrop_Click(object sender, RoutedEventArgs e) => MochiDock.Services.UiAsync.Fire(async () =>
    {
        try { if (ViewModel != null) await ViewModel.StopPhoneDropServerAsync(); }
        catch (Exception ex) { MochiDock.Views.MochiDialog.Notify("Phone drop could not stop; retry Stop", ex.Message); }
    }, "FileShelf");
    private void ApproveDrop_Click(object sender, RoutedEventArgs e) => ViewModel?.AnswerDropProposal(true);
    private void RejectDrop_Click(object sender, RoutedEventArgs e) => ViewModel?.AnswerDropProposal(false);
    private void CopyPhoneLink_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel?.IsPhoneDropRunning == true)
        {
            System.Windows.Clipboard.SetText(ViewModel.DropServerUrl);
        }
    }
}
