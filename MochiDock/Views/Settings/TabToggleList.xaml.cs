using System.ComponentModel;
using System.Windows;
using MochiDock.Core;
using MochiDock.ViewModels;
using CheckBox = System.Windows.Controls.CheckBox;
using UserControl = System.Windows.Controls.UserControl;

namespace MochiDock.Views.Settings;

/// <summary>
/// Compact on/off switches for the header tabs in the dock's Quick Settings card,
/// automatically kept in sync with the user's tab order.
/// </summary>
public partial class TabToggleList : UserControl
{
    private MainViewModel? _hookedVm;

    public TabToggleList()
    {
        InitializeComponent();
        Loaded += (_, _) => { HookVm(); ApplyOrder(); };
        Unloaded += (_, _) => UnhookVm();
        DataContextChanged += (_, _) => { if (IsLoaded) { HookVm(); ApplyOrder(); } };
    }

    private void HookVm()
    {
        var vm = DataContext as MainViewModel;
        if (ReferenceEquals(_hookedVm, vm)) return;
        UnhookVm();
        _hookedVm = vm;
        if (_hookedVm != null)
            _hookedVm.PropertyChanged += OnVmPropertyChanged;
    }

    private void UnhookVm()
    {
        if (_hookedVm != null)
        {
            _hookedVm.PropertyChanged -= OnVmPropertyChanged;
            _hookedVm = null;
        }
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.HeaderTabOrder))
            Dispatcher.BeginInvoke(ApplyOrder);
    }

    private void ApplyOrder()
    {
        var order = (DataContext as MainViewModel)?.HeaderTabOrder ?? HeaderTabOrder.DefaultOrder;
        var current = TabsPanel.Children.OfType<UIElement>().ToList();
        if (current.Count == 0) return;

        var byId = new Dictionary<HeaderTabId, UIElement>();
        var extra = new List<UIElement>();
        foreach (var child in current)
        {
            var label = (child as CheckBox)?.Content as string;
            if (HeaderTabOrder.TryParse(label, out var id) && !byId.ContainsKey(id))
                byId[id] = child;
            else
                extra.Add(child);
        }

        var desired = new List<UIElement>(current.Count);
        foreach (var id in order)
        {
            if (byId.TryGetValue(id, out var el))
                desired.Add(el);
        }
        desired.AddRange(extra);

        if (desired.SequenceEqual(current)) return;

        TabsPanel.Children.Clear();
        foreach (var child in desired)
            TabsPanel.Children.Add(child);
    }
}
