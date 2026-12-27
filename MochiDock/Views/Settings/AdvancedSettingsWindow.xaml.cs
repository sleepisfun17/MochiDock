using UserControl = System.Windows.Controls.UserControl;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using MochiDock.Core;
using MochiDock.Services;
using MochiDock.ViewModels;
using MochiDock.Views.Settings.Sections;

namespace MochiDock.Views.Settings;

/// <summary>
/// The Advanced Settings window: section sidebar on the left, the selected section on the right.
/// It is an ordinary top-level window (no owner, not topmost) so it neither hides with the dock nor inherits its z-order.
/// </summary>
public partial class AdvancedSettingsWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly Dictionary<string, UserControl> _sections = new(StringComparer.OrdinalIgnoreCase);
    private readonly System.Windows.Data.ListCollectionView _sectionsView;
    private bool _selecting;
    private readonly Dictionary<string, double> _scrollOffsets = new(StringComparer.OrdinalIgnoreCase);
    private readonly Stack<string> _backStack = new();
    private readonly Stack<string> _forwardStack = new();
    private bool _navigatingHistory;
    private string? _shownSectionId;

    public AdvancedSettingsWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        // Grouped view: the group headings come from SettingsSection.Group; selection still holds the section objects.
        _sectionsView = new System.Windows.Data.ListCollectionView(SettingsSections.All.ToList());
        _sectionsView.GroupDescriptions.Add(new System.Windows.Data.PropertyGroupDescription(nameof(SettingsSection.Group)));
        _sectionsView.Filter = obj => obj is SettingsSection s && SettingsSections.Matches(s, SidebarSearchBox.Text);
        SidebarList.ItemsSource = _sectionsView;
        SourceInitialized += (s, e) => ApplyChrome(_viewModel.CapsuleTheme);
        PreviewKeyDown += AdvancedSettingsWindow_PreviewKeyDown;
        PreviewMouseUp += AdvancedSettingsWindow_PreviewMouseUp;
        // Settings opened on Home is usually a search for something: the one search box is ready to type in.
        ContentRendered += (s, e) => { if (CurrentSectionId == SettingsSections.Home) SidebarSearchBox.Focus(); };
        ApplyInterfaceScale();
        _viewModel.PropertyChanged += ViewModelPropertyChanged;
        Closed += (s, e) => _viewModel.PropertyChanged -= ViewModelPropertyChanged;
    }

    // The unscaled design size; the window is this times the interface scale, never larger than the display it is on.
    private const double BaseWidth = 900, BaseHeight = 620, BaseMinWidth = 760, BaseMinHeight = 520;
    private double _appliedScale = 1.0;
    private bool _scaleInitialised;

    private void AdvancedSettingsWindow_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (!e.Handled && (Keyboard.Modifiers & ModifierKeys.Alt) == ModifierKeys.Alt)
        {
            if (e.SystemKey == Key.Left || e.Key == Key.Left) { GoBack(); e.Handled = true; return; }
            if (e.SystemKey == Key.Right || e.Key == Key.Right) { GoForward(); e.Handled = true; return; }
        }
        if (e.Key != Key.Escape || e.Handled) return;
        if (!string.IsNullOrEmpty(SidebarSearchBox.Text))
        {
            SidebarSearchBox.Text = "";
            e.Handled = true;
            return;
        }
        if (SectionHost.Content is WhatsNewSectionView whatsNew && whatsNew.ClearSearch()) { e.Handled = true; return; }
        if (Keyboard.FocusedElement is System.Windows.Controls.TextBox { IsReadOnly: true }) return;
        if (Keyboard.FocusedElement is System.Windows.Controls.ComboBox { IsDropDownOpen: true }) return;
        Close();
        e.Handled = true;
    }

    private sealed record SettingSearchItem(string SectionId, string SectionTitle, string Label, string Description);
    private List<SettingSearchItem>? _searchIndex;

    private List<SettingSearchItem> EnsureSearchIndex()
    {
        if (_searchIndex != null) return _searchIndex;
        var list = new List<SettingSearchItem>();
        foreach (var section in SettingsSections.All)
        {
            if (section.Id == SettingsSections.Home) continue;
            if (!_sections.TryGetValue(section.Id, out var view))
            {
                view = CreateSection(section.Id);
                _sections[section.Id] = view;
            }
            foreach (var row in FindRows(view))
            {
                if (!string.IsNullOrWhiteSpace(row.Label))
                    list.Add(new SettingSearchItem(section.Id, section.Title, row.Label, row.Description ?? ""));
            }
        }
        _searchIndex = list;
        return list;
    }

    private void SidebarSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        string query = SidebarSearchBox.Text;
        if (string.IsNullOrWhiteSpace(query))
        {
            SearchResultsList.Visibility = Visibility.Collapsed;
            SearchResultsList.ItemsSource = null;
            SidebarList.Visibility = Visibility.Visible;
            _sectionsView.Refresh();
            NoSearchMatchesText.Visibility = Visibility.Collapsed;
            return;
        }

        var tokens = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var matches = EnsureSearchIndex()
            .Where(item => tokens.All(t =>
                item.Label.Contains(t, StringComparison.OrdinalIgnoreCase) ||
                item.Description.Contains(t, StringComparison.OrdinalIgnoreCase) ||
                item.SectionTitle.Contains(t, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        // Pages that fit by their extra search words come after the rows; choosing one opens the page.
        matches.AddRange(SettingsSections.PagesFor(query, matches.Select(m => m.SectionId))
            .Select(s => new SettingSearchItem(s.Id, s.Title, s.Title, "Whole page")).ToList());

        SidebarList.Visibility = Visibility.Collapsed;
        SearchResultsList.ItemsSource = matches;
        SearchResultsList.Visibility = matches.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        NoSearchMatchesText.Visibility = matches.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SearchResultsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SearchResultsList.SelectedItem is not SettingSearchItem item) return;
        var section = SettingsSections.Find(item.SectionId);
        if (section != null)
        {
            SidebarList.SelectedItem = section;
        }
        ScrollToRowLabel(item.Label);
    }

    private void ScrollToRowLabel(string label)
    {
        if (SectionHost.Content is not DependencyObject root) return;
        var row = FindRows(root).FirstOrDefault(r => string.Equals(r.Label, label, StringComparison.OrdinalIgnoreCase));
        if (row != null) BringRowIntoViewAndHighlight(row, root);
    }

    // After a search picked a section, scroll to the first row whose label or description has every searched word, opening a
    // collapsed group around it, and blink it once so the eye finds it. Waits for layout, since a new section has no size yet.
    private void ScrollToSearchMatch()
    {
        string query = SidebarSearchBox.Text;
        if (string.IsNullOrWhiteSpace(query) || SectionHost.Content is not DependencyObject root) return;
        var tokens = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var row = FindRows(root).FirstOrDefault(r => tokens.All(t =>
            (r.Label + " " + r.Description).Contains(t, StringComparison.OrdinalIgnoreCase)));
        if (row != null) BringRowIntoViewAndHighlight(row, root);
    }

    private void BringRowIntoViewAndHighlight(SettingRow row, DependencyObject root)
    {
        row = ShownRow(root, row);
        for (DependencyObject? up = LogicalTreeHelper.GetParent(row); up != null; up = LogicalTreeHelper.GetParent(up))
            if (up is System.Windows.Controls.Expander { IsExpanded: false } expander) expander.IsExpanded = true;
        Dispatcher.BeginInvoke(() =>
        {
            if (!ReferenceEquals(SectionHost.Content, root) || !row.IsVisible) return;
            row.BringIntoView();
            if (!MochiDock.Controls.MotionTokens.AnimationsEnabled) return;
            var blink = new System.Windows.Media.Animation.DoubleAnimation(0.35, 1.0, MochiDock.Controls.MotionTokens.EnterDuration)
            {
                EasingFunction = MochiDock.Controls.MotionTokens.EaseOut,
            };
            row.BeginAnimation(OpacityProperty, blink);
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    /// <summary>The row itself, or for one that is hidden until its switch is on, that switch: the shown row before it.</summary>
    public static SettingRow ShownRow(DependencyObject root, SettingRow row) =>
        FindRows(root).TakeWhile(r => !ReferenceEquals(r, row)).Append(row).LastOrDefault(r => !IsHidden(r)) ?? row;

    private static bool IsHidden(DependencyObject node)
    {
        for (DependencyObject? up = node; up != null; up = LogicalTreeHelper.GetParent(up))
        {
            if (up is UIElement { Visibility: not Visibility.Visible }) return true;
            if (up is SettingsSectionBase) return false;
        }
        return false;
    }

    // Rows in the logical tree, so rows inside a collapsed group (not in the visual tree yet) are found too.
    private static IEnumerable<SettingRow> FindRows(DependencyObject node)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>())
        {
            if (child is SettingRow row) yield return row;
            foreach (var nested in FindRows(child)) yield return nested;
        }
    }

    private void ViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.EffectiveInterfaceScalePercent)) Dispatcher.BeginInvoke(ApplyInterfaceScale);
    }

    /// <summary>
    /// Scales the settings content like the dock (same effective size, lowered if the window would not fit the display), live: a window the user
    /// already resized keeps its proportions when the size changes.
    /// </summary>
    private void ApplyInterfaceScale()
    {
        double scale = _viewModel.EffectiveInterfaceScalePercent / 100.0;
        double workWidth = SystemParameters.WorkArea.Width, workHeight = SystemParameters.WorkArea.Height;
        try
        {
            var screen = MultiMonitorHelper.GetTargetScreen(_viewModel.Settings.TargetMonitor);
            if (screen != null && screen.WorkingArea.Width > 0 && screen.WorkingArea.Height > 0)
            {
                var (dpiX, dpiY) = MultiMonitorHelper.GetDpiScale(screen, this);
                workWidth = screen.WorkingArea.Width / dpiX;
                workHeight = screen.WorkingArea.Height / dpiY;
            }
        }
        catch (Exception ex) { AppLog.Warn("Settings", ex); }
        scale = Math.Max(0.5, Math.Min(scale, Math.Min(workWidth / BaseMinWidth, workHeight / BaseMinHeight)));

        SettingsRoot.LayoutTransform = new System.Windows.Media.ScaleTransform(scale, scale);
        MinWidth = Math.Min(BaseMinWidth * scale, workWidth);
        MinHeight = Math.Min(BaseMinHeight * scale, workHeight);
        double ratio = _scaleInitialised ? scale / _appliedScale : 1.0;
        double width = _scaleInitialised ? Width * ratio : BaseWidth * scale;
        double height = _scaleInitialised ? Height * ratio : BaseHeight * scale;
        Width = Math.Min(Math.Max(width, MinWidth), workWidth);
        Height = Math.Min(Math.Max(height, MinHeight), workHeight);
        _appliedScale = scale;
        _scaleInitialised = true;
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        ApplyInterfaceScale();
    }

    public string CurrentSectionId => (SidebarList.SelectedItem as SettingsSection)?.Id ?? SettingsSections.All[0].Id;

    /// <summary>Selects a section by id or deep-link alias; unknown targets select the first section.</summary>
    public void NavigateTo(string? target)
    {
        var section = SettingsSections.Find(SettingsSections.Resolve(target))!;
        if (!SettingsSections.Matches(section, SidebarSearchBox.Text)) SidebarSearchBox.Text = "";
        if (!ReferenceEquals(SidebarList.SelectedItem, section)) SidebarList.SelectedItem = section;
        else ShowSection(section);
        if (SettingsSections.RowOf(target) is { } label) ScrollToRowLabel(label);
        // A link from the dock can open a section far down the sidebar: show where it is, once the list is laid out.
        Dispatcher.BeginInvoke(() => SidebarList.ScrollIntoView(section), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void BackButton_Click(object sender, RoutedEventArgs e) => GoBack();
    private void ForwardButton_Click(object sender, RoutedEventArgs e) => GoForward();

    private void AdvancedSettingsWindow_PreviewMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.XButton1) { GoBack(); e.Handled = true; }
        else if (e.ChangedButton == MouseButton.XButton2) { GoForward(); e.Handled = true; }
    }

    private void GoBack()
    {
        if (_backStack.Count == 0) return;
        string targetId = _backStack.Pop();
        if (_shownSectionId != null) _forwardStack.Push(_shownSectionId);
        NavigateFromHistory(targetId);
    }

    private void GoForward()
    {
        if (_forwardStack.Count == 0) return;
        string targetId = _forwardStack.Pop();
        if (_shownSectionId != null) _backStack.Push(_shownSectionId);
        NavigateFromHistory(targetId);
    }

    private void NavigateFromHistory(string targetId)
    {
        _navigatingHistory = true;
        try { NavigateTo(targetId); }
        finally { _navigatingHistory = false; UpdateHistoryButtons(); }
    }

    private void UpdateHistoryButtons()
    {
        BackButton.IsEnabled = _backStack.Count > 0;
        ForwardButton.IsEnabled = _forwardStack.Count > 0;
    }

    private void SidebarList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SidebarList.SelectedItem is SettingsSection section) ShowSection(section);
    }

    private void ShowSection(SettingsSection section)
    {
        if (_selecting) return;
        _selecting = true;
        try
        {
            // Text boxes commit on LostFocus, so leaving the section commits whatever is being edited; keep focus when typing in the sidebar search box.
            if (!SidebarSearchBox.IsKeyboardFocusWithin) Keyboard.ClearFocus();
            if (!_sections.TryGetValue(section.Id, out var view))
            {
                view = CreateSection(section.Id);
                _sections[section.Id] = view;
            }
            // Each section keeps its own scroll position while the window is open; a section not visited yet starts at the top.
            bool switching = _shownSectionId != section.Id;
            if (switching && _shownSectionId != null)
            {
                _scrollOffsets[_shownSectionId] = SectionScroller.VerticalOffset;
                if (!_navigatingHistory)
                {
                    _backStack.Push(_shownSectionId);
                    _forwardStack.Clear();
                }
            }
            SectionTitle.Text = section.Title;
            SectionDescription.Text = section.Description;
            SectionHost.Content = view;
            _shownSectionId = section.Id;
            UpdateHistoryButtons();
            if (switching)
            {
                PlaySectionTransition();
                double offset = _scrollOffsets.TryGetValue(section.Id, out double saved) ? saved : 0;
                SectionScroller.ScrollToVerticalOffset(0);
                // The new content's height is known only after layout; skip the restore if another section was opened meanwhile.
                if (offset > 0 && string.IsNullOrWhiteSpace(SidebarSearchBox.Text))
                    Dispatcher.BeginInvoke(() => { if (ReferenceEquals(SectionHost.Content, view)) SectionScroller.ScrollToVerticalOffset(offset); },
                        System.Windows.Threading.DispatcherPriority.Loaded);
            }
            ScrollToSearchMatch();
        }
        finally { _selecting = false; }
    }

    private void PlaySectionTransition()
    {
        if (!MochiDock.Controls.MotionTokens.AnimationsEnabled) return;
        var duration = TimeSpan.FromMilliseconds(120);
        var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
        if (SectionHost.RenderTransform is not System.Windows.Media.TranslateTransform shift)
        {
            shift = new System.Windows.Media.TranslateTransform();
            SectionHost.RenderTransform = shift;
        }
        SectionHost.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0.0, 1.0, duration) { EasingFunction = ease });
        shift.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, new System.Windows.Media.Animation.DoubleAnimation(6.0, 0.0, duration) { EasingFunction = ease });
    }

    // Sections are created on first visit and then kept. Every id in SettingsSections has a view; an unknown id is a missing mapping,
    // logged and shown as Theme & Dock rather than crashing the window.
    private UserControl CreateSection(string id) => id switch
    {
        SettingsSections.Home => CreateHomeSection(),
        SettingsSections.Privacy => new PrivacySectionView { DataContext = _viewModel },
        SettingsSections.Shortcuts => new ShortcutsSectionView { DataContext = _viewModel },
        SettingsSections.Capsule => new CapsuleSectionView { DataContext = _viewModel },
        SettingsSections.OtherApps => new OtherAppsSectionView { DataContext = _viewModel },
        SettingsSections.WhatsNew => new WhatsNewSectionView { DataContext = _viewModel },
        SettingsSections.Data => new DataSectionView { DataContext = _viewModel },
        SettingsSections.Health => new HealthSectionView { DataContext = _viewModel },
        SettingsSections.WhatsApp => new WhatsAppSectionView { DataContext = _viewModel },
        SettingsSections.Email => new EmailSectionView { DataContext = _viewModel },
        SettingsSections.Notifications => new NotificationsSectionView { DataContext = _viewModel },
        SettingsSections.Appearance => new AppearanceSectionView { DataContext = _viewModel },
        SettingsSections.Mascot => new MascotSectionView { DataContext = _viewModel },
        SettingsSections.Gaming => new GamingSectionView { DataContext = _viewModel },
        SettingsSections.Display => new DisplaySectionView { DataContext = _viewModel },
        SettingsSections.Hardware => new HardwareSectionView { DataContext = _viewModel },
        SettingsSections.Taskbar => new TaskbarSectionView { DataContext = _viewModel },
        SettingsSections.Location => new LocationSectionView { DataContext = _viewModel },
        SettingsSections.Calendar => new CalendarSectionView { DataContext = _viewModel },
        SettingsSections.Tabs => new TabsSectionView { DataContext = _viewModel },
        SettingsSections.Scenes => new ScenesSectionView { DataContext = _viewModel },
        SettingsSections.Music => new MusicSectionView { DataContext = _viewModel },
        SettingsSections.AiUsage => new AiUsageSectionView { DataContext = _viewModel },
        _ => UnknownSection(id),
    };

    private HomeSectionView CreateHomeSection()
    {
        var home = new HomeSectionView { DataContext = _viewModel };
        home.SectionRequested += sectionId =>
        {
            var section = SettingsSections.Find(sectionId);
            if (section != null) SidebarList.SelectedItem = section;
        };
        return home;
    }

    private UserControl UnknownSection(string id)
    {
        AppLog.Warn("Settings", $"No view for settings section '{id}'; showing Theme & Dock.");
        return new AppearanceSectionView { DataContext = _viewModel };
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        Keyboard.ClearFocus(); // commit a text box that still has focus
        base.OnClosing(e);
    }

    // ---- Caption colour: follow the capsule theme (dark caption for Default, light for Matcha) ------------------------------
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

    public void ApplyChrome(string theme)
    {
        try
        {
            var handle = new WindowInteropHelper(this).Handle;
            if (handle == IntPtr.Zero) return;
            int dark = MochiDock.Core.ThemePolicy.IsDark(theme) ? 1 : 0;   // Default, Hojicha and KuroNight get the dark caption
            DwmSetWindowAttribute(handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
        }
        catch (Exception ex) { AppLog.Warn("Settings", ex); }
    }
}
