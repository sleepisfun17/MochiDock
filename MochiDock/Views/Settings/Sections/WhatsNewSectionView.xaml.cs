using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using MochiDock.Core;
using MochiDock.Services;
using MochiDock.ViewModels;

namespace MochiDock.Views.Settings.Sections;

/// <summary>
/// The What's New page: every version's changes from the changelog built into the app, with the versions of a waiting update on
/// top. The installed version (and an available one) starts open, older ones are one line each until clicked.
/// </summary>
public partial class WhatsNewSectionView : SettingsSectionBase
{
    private readonly DispatcherTimer _findDelay = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly Dictionary<string, bool> _opened = new(StringComparer.OrdinalIgnoreCase);
    private UpdatesViewModel? _updates;
    private string? _shown;

    public WhatsNewSectionView()
    {
        InitializeComponent();
        _findDelay.Tick += (_, _) => { _findDelay.Stop(); ShowReleases(); };
        Loaded += (_, _) => Follow(ViewModel?.Updates);
        Unloaded += (_, _) => { _findDelay.Stop(); Follow(null); };
    }

    protected override void LoadFromSettings() => ShowReleases();

    private void Follow(UpdatesViewModel? updates)
    {
        if (ReferenceEquals(_updates, updates)) return;
        if (_updates != null) _updates.PropertyChanged -= Updates_PropertyChanged;
        _updates = updates;
        if (_updates != null) _updates.PropertyChanged += Updates_PropertyChanged;
    }

    private void Updates_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(UpdatesViewModel.AvailableUpdate)) ShowReleases();
    }

    private void ShowReleases()
    {
        if (ViewModel is { } vm) ShowReleases(vm.Updates.AvailableReleases, vm.Updates.ReleaseHistory, vm.Updates.CurrentVersionText);
    }

    /// <summary>Fills the list, unless it already shows the same thing (settings changes refresh the page too).</summary>
    internal void ShowReleases(IReadOnlyList<ReleaseNotes> available, IReadOnlyList<ReleaseNotes> history, string installed)
    {
        // One letter would match nearly everything, so the search starts at two.
        string query = FindBox.Text.Trim();
        if (query.Length < 2) query = "";
        string key = string.Join('|', available.Select(r => r.Version).Append(installed).Append(DateDisplay.Current.ToString()).Append(query));
        if (key == _shown) return;
        _shown = key;

        var all = available.Concat(history.Where(h => available.All(a => a.Version != h.Version))).ToList();
        var found = ReleaseHistory.Search(all, query);
        bool installedIsListed = all.Any(r => r.Version == installed);
        ReleaseList.ItemsSource = found.Select(r =>
        {
            int newer = available.TakeWhile(a => a.Version != r.Version).Count();
            string badge = newer == 0 && available.Count > 0 ? "Available" : newer < available.Count ? "Not installed" : r.Version == installed ? "Installed" : "";
            bool open = badge.Length > 0 || (!installedIsListed && r.Version == all[0].Version);
            return new ReleaseItem(r, badge, query.Length > 0 || _opened.GetValueOrDefault(r.Version, open),
                query.Length > 0 ? null : isOpen => _opened[r.Version] = isOpen);
        }).ToList();
        NothingFoundText.Text = query.Length > 0 ? $"No change mentions “{query}”." : "The release notes could not be read. They are on GitHub too.";
        NothingFoundText.Visibility = found.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>One version in the list. What the user opens or closes is remembered, except while searching.</summary>
    internal sealed class ReleaseItem(ReleaseNotes notes, string badge, bool isExpanded, Action<bool>? toggled)
    {
        private bool _isExpanded = isExpanded;

        public string Version => notes.Version;
        public string Date { get; } = notes.Date is { } d ? DateDisplay.Full(d.ToDateTime(TimeOnly.MinValue)) : "";
        public string Badge => badge;
        public bool HasBadge => badge.Length > 0;
        public string Counts { get; } = notes.CountSummary;
        public IReadOnlyList<ReleaseChangeGroup> ShownGroups { get; } = notes.Groups;
        public string AccessibleName => string.Join(", ", new[] { "Version " + Version, badge, Date, Counts }.Where(s => s.Length > 0));

        public bool IsExpanded
        {
            get => _isExpanded;
            set
            {
                if (_isExpanded == value) return;
                _isExpanded = value;
                toggled?.Invoke(value);
            }
        }
    }

    private void FindBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _findDelay.Stop();
        _findDelay.Start();
    }

    /// <summary>Esc in the search box: clears it and returns true, or false when there is nothing to clear.</summary>
    internal bool ClearSearch()
    {
        if (!FindBox.IsKeyboardFocused || FindBox.Text.Length == 0) return false;
        FindBox.Text = "";
        return true;
    }

    private void InstallUpdate_Click(object sender, RoutedEventArgs e) => UiAsync.Fire(async () =>
    {
        if (ViewModel is { } vm) await vm.Updates.InstallAsync();
    }, "WhatsNewSection");

    private void CancelUpdate_Click(object sender, RoutedEventArgs e) => ViewModel?.Updates.CancelDownload();

    private void ViewReleases_Click(object sender, RoutedEventArgs e) => UpdatesViewModel.OpenAllReleasesPage();
}
