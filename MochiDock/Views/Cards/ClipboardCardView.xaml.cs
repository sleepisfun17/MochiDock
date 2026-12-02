using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MochiDock.Models;
using MochiDock.ViewModels;
using Button = System.Windows.Controls.Button;
using DataObject = System.Windows.DataObject;
using DragDropEffects = System.Windows.DragDropEffects;
using DragEventArgs = System.Windows.DragEventArgs;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Point = System.Windows.Point;
using UserControl = System.Windows.Controls.UserControl;

namespace MochiDock.Views.Cards;

public partial class ClipboardCardView : UserControl
{
    private const string PinnedDragFormat = "MochiDock.PinnedClipboardItem";
    private Point _dragStartPoint;
    private FrameworkElement? _dragSourceRow;
    private Grid? _activeDropRow;
    private bool _suppressNextCopyClick;

    public ClipboardCardView()
    {
        InitializeComponent();
    }

    private MainViewModel? ViewModel => DataContext as MainViewModel;

    private async void CopyItem_Click(object sender, RoutedEventArgs e)
    {
        if (_suppressNextCopyClick)
        {
            _suppressNextCopyClick = false;
            return;
        }

        if (sender is not Button && IsInsideInteractiveChild(e.OriginalSource as DependencyObject))
            return;

        if (sender is FrameworkElement fe && fe.DataContext is ClipboardHistoryItem item)
        {
            ViewModel?.RecallClipboard(item);
            if (sender is Button copyButton)
            {
                copyButton.Content = "Copied";
                await System.Threading.Tasks.Task.Delay(1200);
                if (IsLoaded && Equals(copyButton.Content, "Copied"))
                    copyButton.Content = "Copy";
            }
        }
    }

    private void ToggleExpand_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is ClipboardHistoryItem item)
        {
            item.IsExpanded = !item.IsExpanded;
            e.Handled = true;
        }
    }

    private void PinItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is ClipboardHistoryItem item)
        {
            ViewModel?.TogglePinClipboard(item);
        }
    }

    private void ClearUnpinned_Click(object sender, RoutedEventArgs e)
    {
        ViewModel?.ClearUnpinnedClipboard();
    }

    private void ItemRow_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _suppressNextCopyClick = false;
        _dragSourceRow = null;

        if (IsInsideButton(e.OriginalSource as DependencyObject))
            return;

        if (sender is FrameworkElement row && row.DataContext is ClipboardHistoryItem { IsPinned: true })
        {
            _dragStartPoint = e.GetPosition(this);
            _dragSourceRow = row;
        }
    }

    private void ItemRow_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragSourceRow is not { } row)
            return;
        if (row.DataContext is not ClipboardHistoryItem { IsPinned: true } item)
        {
            _dragSourceRow = null;
            return;
        }

        Point current = e.GetPosition(this);
        if (Math.Abs(current.X - _dragStartPoint.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(current.Y - _dragStartPoint.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        _dragSourceRow = null;
        _suppressNextCopyClick = true;
        double originalOpacity = row.Opacity;
        row.Opacity = 0.45;
        var vm = ViewModel;
        if (vm != null) vm.IsDraggingInDock = true;
        try
        {
            var data = new DataObject(PinnedDragFormat, item);
            System.Windows.DragDrop.DoDragDrop(row, data, DragDropEffects.Move);
        }
        finally
        {
            if (vm != null)
            {
                vm.IsDraggingInDock = false;
                bool cursorInsideDock = Window.GetWindow(this)?.IsMouseOver ?? IsMouseOver;
                vm.IsAutoCollapseDeferred = !cursorInsideDock;
            }
            row.Opacity = originalOpacity;
            ClearDropIndicator();
            _suppressNextCopyClick = false;
        }
    }

    private void ItemRow_DragOver(object sender, DragEventArgs e)
    {
        if (sender is not Grid row ||
            row.DataContext is not ClipboardHistoryItem { IsPinned: true } target ||
            !e.Data.GetDataPresent(PinnedDragFormat) ||
            e.Data.GetData(PinnedDragFormat) is not ClipboardHistoryItem source ||
            ReferenceEquals(source, target))
        {
            ClearDropIndicator();
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            return;
        }

        bool insertAfter = e.GetPosition(row).Y > row.ActualHeight / 2.0;
        ShowDropIndicator(row, insertAfter);
        e.Effects = DragDropEffects.Move;
        e.Handled = true;
    }

    private void ItemRow_Drop(object sender, DragEventArgs e)
    {
        ClearDropIndicator();
        if (sender is Grid row &&
            row.DataContext is ClipboardHistoryItem { IsPinned: true } target &&
            e.Data.GetDataPresent(PinnedDragFormat) &&
            e.Data.GetData(PinnedDragFormat) is ClipboardHistoryItem source &&
            !ReferenceEquals(source, target))
        {
            bool insertAfter = e.GetPosition(row).Y > row.ActualHeight / 2.0;
            ViewModel?.MovePinnedClipboard(source, target, insertAfter);
        }
        e.Handled = true;
    }

    private void ItemRow_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Alt) == 0) return;
        if (sender is not FrameworkElement row || row.DataContext is not ClipboardHistoryItem { IsPinned: true } item)
            return;

        if (e.SystemKey == Key.Up || e.Key == Key.Up)
        {
            ViewModel?.MovePinnedClipboardByOffset(item, -1);
            e.Handled = true;
        }
        else if (e.SystemKey == Key.Down || e.Key == Key.Down)
        {
            ViewModel?.MovePinnedClipboardByOffset(item, 1);
            e.Handled = true;
        }
    }

    private void ShowDropIndicator(Grid row, bool insertAfter)
    {
        if (!ReferenceEquals(_activeDropRow, row))
            ClearDropIndicator();

        _activeDropRow = row;
        if (row.FindName("TopDropIndicator") is UIElement top)
            top.Visibility = insertAfter ? Visibility.Collapsed : Visibility.Visible;
        if (row.FindName("BottomDropIndicator") is UIElement bottom)
            bottom.Visibility = insertAfter ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ClearDropIndicator()
    {
        if (_activeDropRow == null) return;
        if (_activeDropRow.FindName("TopDropIndicator") is UIElement top)
            top.Visibility = Visibility.Collapsed;
        if (_activeDropRow.FindName("BottomDropIndicator") is UIElement bottom)
            bottom.Visibility = Visibility.Collapsed;
        _activeDropRow = null;
    }

    private static bool IsInsideButton(DependencyObject? source)
    {
        while (source != null)
        {
            if (source is Button) return true;
            source = VisualTreeHelper.GetParent(source);
        }
        return false;
    }

    private static bool IsInsideInteractiveChild(DependencyObject? source)
    {
        while (source != null)
        {
            if (source is Button || source is System.Windows.Controls.Primitives.ScrollBar)
                return true;
            source = VisualTreeHelper.GetParent(source);
        }
        return false;
    }
}
