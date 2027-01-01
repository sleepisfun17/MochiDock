using System;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Data;
using MochiDock.Core;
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

    // The list shows a filtered view of the history (search box and kind); the history itself is never changed by filtering.
    private ListCollectionView? _view;
    private ObservableCollection<ClipboardHistoryItem>? _source;

    public ClipboardCardView()
    {
        InitializeComponent();
        foreach (var (kind, label) in ClipboardFilter.Kinds)
            KindCombo.Items.Add(new ComboBoxItem { Content = label, Tag = kind });
        KindCombo.SelectedIndex = 0;
        Loaded += (_, _) => AttachHistory();
        Unloaded += (_, _) => DetachHistory();
        DataContextChanged += (_, _) => { if (IsLoaded) AttachHistory(); };
    }

    private MainViewModel? ViewModel => DataContext as MainViewModel;

    private void ScreenText_Click(object sender, RoutedEventArgs e) => ViewModel?.RequestScreenText();
    private void ScreenColor_Click(object sender, RoutedEventArgs e) => ViewModel?.RequestScreenColor();

    private ClipboardFilterKind SelectedKind => KindCombo.SelectedItem is ComboBoxItem { Tag: ClipboardFilterKind kind } ? kind : ClipboardFilterKind.All;

    private void AttachHistory()
    {
        var source = ViewModel?.ClipboardHistory;
        if (_view != null && ReferenceEquals(source, _source)) return;
        DetachHistory();
        if (source == null) return;
        _source = source;
        _view = new ListCollectionView(source) { Filter = o => o is ClipboardHistoryItem item && ClipboardFilter.Matches(item.SearchText, item.IsPinned, SearchBox.Text, SelectedKind, item.IsImage) };
        // Pinning or unpinning while "Pinned" is selected adds or removes the row at once.
        _view.IsLiveFiltering = true;
        _view.LiveFilteringProperties.Add(nameof(ClipboardHistoryItem.IsPinned));
        ItemsList.ItemsSource = _view;
        source.CollectionChanged += History_CollectionChanged;
        UpdateEmptyState();
    }

    private void DetachHistory()
    {
        if (_source != null) _source.CollectionChanged -= History_CollectionChanged;
        _source = null;
        _view?.DetachFromSourceCollection();
        _view = null;
        ItemsList.ItemsSource = null;
    }

    private void History_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => UpdateEmptyState();

    private void ApplyFilter()
    {
        _view?.Refresh();
        UpdateEmptyState();
    }

    private void UpdateEmptyState()
    {
        int total = _source?.Count ?? 0;
        bool nothingShown = _view == null || _view.Count == 0;
        string text = ClipboardFilter.EmptyText(total, SearchBox.Text, SelectedKind);
        EmptyText.Text = text;
        bool hasFilter = !string.IsNullOrEmpty(SearchBox.Text) || SelectedKind != ClipboardFilterKind.All;
        ClearFilterButton.Visibility = nothingShown && hasFilter ? Visibility.Visible : Visibility.Collapsed;
        EmptyState.IsHitTestVisible = ClearFilterButton.Visibility == Visibility.Visible;
        EmptyState.Visibility = nothingShown && text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        ClearUnpinnedButton.IsEnabled = _source != null && _source.Any(x => !x.IsPinned);
    }

    private void ClearFilter_Click(object sender, RoutedEventArgs e)
    {
        SearchBox.Clear();
        KindCombo.SelectedIndex = 0;
        ApplyFilter();
    }

    private void ItemBorder_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Space)) return;
        if (e.OriginalSource is DependencyObject src && IsInsideInteractiveChild(src)) return;
        if (sender is FrameworkElement { DataContext: ClipboardHistoryItem item })
        {
            ViewModel?.RecallClipboard(item);
            e.Handled = true;
        }
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => ApplyFilter();

    private void SearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && SearchBox.Text.Length > 0) { SearchBox.Clear(); e.Handled = true; }
    }

    private void KindCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded) ApplyFilter();
    }

    private void CopyItem_Click(object sender, RoutedEventArgs e) => MochiDock.Services.UiAsync.Fire(async () =>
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
    }, "ClipboardCard");

    private void ReadImageText_Click(object sender, RoutedEventArgs e) => MochiDock.Services.UiAsync.Fire(async () =>
    {
        e.Handled = true;
        if (sender is not FrameworkElement { DataContext: ClipboardHistoryItem { IsImage: true } item } || item.ReadLabel != ClipboardHistoryItem.CopyTextLabel || ViewModel is not { } vm) return;
        item.ReadLabel = "Reading…";
        try { item.ReadLabel = await vm.CopyTextFromImageAsync(item); }
        catch (Exception ex) { MochiDock.Services.AppLog.Warn("ImageText", ex); item.ReadLabel = "Could not read the image"; }
        await System.Threading.Tasks.Task.Delay(3000);
        item.ReadLabel = ClipboardHistoryItem.CopyTextLabel;
    }, "ClipboardCard");

    private void SendToPhone_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not FrameworkElement { DataContext: ClipboardHistoryItem item } || ViewModel is not { } vm) return;
        // One that is on the Phone Drop page is taken back there, also when the folder was linked since.
        if (vm.ClipboardIsLinked && !item.IsShared) MochiDock.Services.UiAsync.Fire(() => vm.SendClipboardTextAsync(item), "ClipboardCard");
        else vm.ShareClipboardText(item, !item.IsShared);
    }

    private void AddAsTask_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is FrameworkElement { DataContext: ClipboardHistoryItem item }) ViewModel?.RequestMessageTask(item);
    }

    private void NameItem_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not FrameworkElement { DataContext: ClipboardHistoryItem item } anchor) return;
        NamePrompt.Show(anchor, "Name of the pinned item", item.Name, ClipboardPolicy.MaxNameLength, name => { ViewModel?.NamePinnedClipboard(item, name); ApplyFilter(); });
    }

    private void SaveImage_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not FrameworkElement { DataContext: ClipboardHistoryItem { ImagePng: { } png } item }) return;
        var vm = ViewModel;
        if (vm != null) vm.IsDraggingInDock = true;   // keeps the dock open behind the dialog
        try
        {
            var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "PNG image (*.png)|*.png", FileName = $"Image {item.CopiedAt:yyyy-MM-dd HHmmss}.png" };
            if (dialog.ShowDialog(Window.GetWindow(this)) == true) System.IO.File.WriteAllBytes(dialog.FileName, png);
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { MochiDialog.Notify("Save image", ex.Message, Window.GetWindow(this)); }
        finally
        {
            if (vm != null)
            {
                vm.IsDraggingInDock = false;
                vm.IsAutoCollapseDeferred = !(Window.GetWindow(this)?.IsMouseOver ?? IsMouseOver);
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
            MochiDock.Services.SafeDrag.Start(row, data, DragDropEffects.Move);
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
