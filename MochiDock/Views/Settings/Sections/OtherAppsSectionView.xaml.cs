using System.ComponentModel;
using System.Windows;
using MochiDock.Core;
using MochiDock.ViewModels;

namespace MochiDock.Views.Settings.Sections;

/// <summary>
/// Discord and other apps: whether Windows lets MochiDock read notifications at all (one permission for every app), and which
/// apps besides Discord go to the Apps card. Muting Discord or these apps is in Notifications.
/// </summary>
public partial class OtherAppsSectionView : SettingsSectionBase
{
    private MainViewModel? _subscribedVm;

    public OtherAppsSectionView()
    {
        InitializeComponent();
        Loaded += (s, e) => SubscribeVm();
        Unloaded += (s, e) => UnsubscribeVm();
    }

    private void SubscribeVm()
    {
        if (ReferenceEquals(_subscribedVm, ViewModel)) return;
        UnsubscribeVm();
        _subscribedVm = ViewModel;
        if (_subscribedVm != null) _subscribedVm.PropertyChanged += ViewModel_PropertyChanged;
    }

    private void UnsubscribeVm()
    {
        if (_subscribedVm != null) _subscribedVm.PropertyChanged -= ViewModel_PropertyChanged;
        _subscribedVm = null;
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.UnwatchedRecentApps)) RefreshRecentAppsCombo();
        else if (e.PropertyName == nameof(MainViewModel.NotificationAccessAllowed)) ShowAccess();
    }

    protected override void LoadFromSettings()
    {
        if (ViewModel is not { } vm) return;
        WatchAllAppsCheck.IsChecked = vm.Settings.WatchAllApps;
        UpdateWatchAllUi(vm.Settings.WatchAllApps);
        WatchedAppsList.ItemsSource = vm.WatchedApps.ToList();
        RefreshRecentAppsCombo();
        ShowAccess();
    }

    // Allowed, denied (with what to do) or not answered yet; the same state Health shows.
    private void ShowAccess()
    {
        bool? allowed = ViewModel?.NotificationAccessAllowed;
        AccessText.Text = allowed switch { true => "Allowed", false => "Denied", _ => "Waiting for Windows" };
        AccessRow.Validation = allowed == false
            ? "Windows denies access, so Discord and other apps stay silent. Turn it on in Windows Settings > Privacy & security > Notifications. MochiDock connects by itself within a few seconds. Restart it if it does not."
            : "";
    }

    private void RefreshRecentAppsCombo()
    {
        if (ViewModel == null) return;
        var selected = RecentAppsCombo.SelectedItem as WatchedApp;
        var items = ViewModel.UnwatchedRecentApps;
        RecentAppsCombo.ItemsSource = items;
        if (selected != null)
        {
            var match = items.FirstOrDefault(r => AppNotificationFilter.Same(r, selected));
            if (match != null) { RecentAppsCombo.SelectedItem = match; return; }
        }
        if (RecentAppsCombo.SelectedIndex < 0 && items.Count > 0) RecentAppsCombo.SelectedIndex = 0;
    }

    private void UpdateWatchAllUi(bool watchAll)
    {
        AppsAddRow.IsEnabled = !watchAll;
        AppsAddRow.Opacity = watchAll ? 0.5 : 1.0;
        WatchedAppsList.IsEnabled = !watchAll;
        WatchedAppsList.Opacity = watchAll ? 0.5 : 1.0;
    }

    private void WatchAllApps_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || Loading) return;
        bool on = WatchAllAppsCheck.IsChecked == true;
        ViewModel?.SetWatchAllApps(on);
        UpdateWatchAllUi(on);
    }

    private void AddRecentApp_Click(object sender, RoutedEventArgs e)
    {
        if (RecentAppsCombo.SelectedItem is not WatchedApp app)
        {
            AppsAddRow.Validation = "No other app has sent a notification since MochiDock started. Type its name instead.";
            return;
        }
        AppsAddRow.Validation = "";
        ViewModel?.WatchApp(app);
        LoadFromSettings();
    }

    private void AddAppByName_Click(object sender, RoutedEventArgs e)
    {
        string name = AppNameBox.Text.Trim();
        if (name.Length == 0) { AppsAddRow.Validation = "Type the app's name as Windows shows it on its notifications."; return; }
        if (AppNotificationFilter.IsDiscord(name, "")) { AppsAddRow.Validation = "Discord already has its own card."; return; }
        AppsAddRow.Validation = "";
        ViewModel?.WatchApp(new WatchedApp(name, ""));
        AppNameBox.Text = "";
        LoadFromSettings();
    }

    private void AppName_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter) return;
        AddAppByName_Click(sender, e);
        e.Handled = true;
    }

    private void RemoveApp_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: WatchedApp app }) ViewModel?.UnwatchApp(app);
        LoadFromSettings();
    }
}
