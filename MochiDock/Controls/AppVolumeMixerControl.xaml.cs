using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using MochiDock.Core;
using MochiDock.Services;
using MochiDock.ViewModels;
using UserControl = System.Windows.Controls.UserControl;

namespace MochiDock.Controls;

/// <summary>
/// Shared per-application audio volume mixer used by the Control Center flyout, Controls tab, and Media card.
/// Shows app icons, per-app volume sliders, mute toggles, and Pin/Lock toggles that persist across restarts and playback outputs.
/// </summary>
public partial class AppVolumeMixerControl : UserControl
{
    public static readonly DependencyProperty CompactProperty = DependencyProperty.Register(
        nameof(Compact), typeof(bool), typeof(AppVolumeMixerControl), new PropertyMetadata(false));

    public bool Compact
    {
        get => (bool)GetValue(CompactProperty);
        set => SetValue(CompactProperty, value);
    }

    private readonly AudioSessionService _fallbackSessions = new();
    private readonly DispatcherTimer _refreshTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly DispatcherTimer _levelTimer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private readonly AppAudioMeters _meters = new();
    private readonly ObservableCollection<MixerRow> _rows = [];
    private MainViewModel? _hookedVm;
    private string? _draggingGroupKey;
    private bool _isSyncing;
    private bool _refreshAfterDrag;

    internal bool IsDragging => _draggingGroupKey != null;
    internal ObservableCollection<MixerRow> Rows => _rows;

    private static readonly Geometry SpeakerOnGeometry = CreateFrozenGeometry(
        "M2,5.5 L4.5,5.5 L8,2.5 L8,11.5 L4.5,8.5 L2,8.5 Z M10.2,4.8 A3.2,3.2 0 0 1 10.2,9.2 M12,3.1 A5.4,5.4 0 0 1 12,10.9");
    private static readonly Geometry SpeakerMutedGeometry = CreateFrozenGeometry(
        "M2,5.5 L4.5,5.5 L8,2.5 L8,11.5 L4.5,8.5 L2,8.5 Z M10.2,5 L13.4,9 M13.4,5 L10.2,9");

    private static Geometry CreateFrozenGeometry(string data)
    {
        var g = Geometry.Parse(data);
        g.Freeze();
        return g;
    }

    /// <summary>Raised after each refresh with the active session count.</summary>
    public event Action<int>? SessionCountChanged;

    public AppVolumeMixerControl()
    {
        InitializeComponent();
        RowsList.ItemsSource = _rows;
        ListSliderWheel.Attach(MixerScroll, () => Vm?.VolumeScrollStep ?? MochiDock.Core.AudioMixer.DefaultVolumeScrollStep);
        // The thumb's own drag events cover every way a drag starts and ends. The sliders' mouse-down events do not: a press on the
        // track is already handled by the slider (IsMoveToPointEnabled), so they never ran for it.
        RowsList.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler(Slider_DragStarted));
        RowsList.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) => StopDragging()));
        _refreshTimer.Tick += (_, _) => { if (IsVisible && _draggingGroupKey == null) RefreshRows(); };
        _levelTimer.Tick += (_, _) => ShowLevels(_meters.Peak);
        Loaded += (_, _) => { HookVm(); SyncPolling(); };
        Unloaded += (_, _) => { StopDragging(); StopPolling(); UnhookVm(); };
        IsVisibleChanged += (_, _) => SyncPolling();
        DataContextChanged += (_, _) => { if (IsLoaded) { HookVm(); SyncPolling(); } };
    }

    private MainViewModel? Vm => DataContext as MainViewModel;
    private AudioSessionService Sessions => Vm?.AudioSessions ?? _fallbackSessions;

    private void HookVm()
    {
        var vm = Vm;
        if (ReferenceEquals(_hookedVm, vm)) return;
        UnhookVm();
        _hookedVm = vm;
        if (_hookedVm != null)
        {
            _hookedVm.PinnedAppVolumesChanged += OnExternalChanged;
            if (_hookedVm.AppVolumeGuard != null) _hookedVm.AppVolumeGuard.SessionsChanged += OnExternalChanged;
        }
    }

    private void UnhookVm()
    {
        if (_hookedVm != null)
        {
            _hookedVm.PinnedAppVolumesChanged -= OnExternalChanged;
            if (_hookedVm.AppVolumeGuard != null) _hookedVm.AppVolumeGuard.SessionsChanged -= OnExternalChanged;
            _hookedVm = null;
        }
    }

    private void OnExternalChanged() =>
        Dispatcher.BeginInvoke(() => { if (IsVisible && _draggingGroupKey == null) RefreshRows(); });

    private void SyncPolling()
    {
        if (IsLoaded && IsVisible)
        {
            RefreshRows();
            _refreshTimer.Start();
            _levelTimer.Start();
        }
        else
        {
            StopDragging();
            StopPolling();
        }
    }

    private void StopPolling()
    {
        _refreshTimer.Stop();
        _levelTimer.Stop();
        _meters.Clear();
        foreach (var row in _rows) row.ShowPeak(0, reset: true);
    }

    /// <summary>Moves every row's level bar. Runs during a drag too: it changes no volume and no order.</summary>
    internal void ShowLevels(Func<string, float> peak)
    {
        foreach (var row in _rows) row.ShowPeak(peak(row.GroupKey));
    }

    /// <summary>Reads current WASAPI sessions and reconciles rows in place without recreating sliders.</summary>
    public void RefreshRows()
    {
        // A refresh can reorder or remove the row in the user's hand, which would end the drag; it runs when the drag ends.
        if (_draggingGroupKey != null) { _refreshAfterDrag = true; return; }
        _refreshAfterDrag = false;
        var vm = Vm;
        var pinnedKeys = vm?.GetPinnedAppVolumeKeys();
        var sessions = Sessions.GetSessions(pinnedKeys, IsVisible ? _meters : null);
        SessionCountChanged?.Invoke(sessions.Count);
        EmptyText.Visibility = sessions.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        var activeKeys = new HashSet<string>(sessions.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var s in sessions) activeKeys.Add(s.GroupKey);

        for (int i = _rows.Count - 1; i >= 0; i--)
        {
            if (!activeKeys.Contains(_rows[i].GroupKey))
                _rows.RemoveAt(i);
        }

        Thickness padding = Compact ? new Thickness(7, 5, 7, 5) : new Thickness(9, 7, 9, 7);
        _isSyncing = true;
        try
        {
            for (int i = 0; i < sessions.Count; i++)
            {
                var s = sessions[i];
                bool pinned = pinnedKeys?.Contains(s.GroupKey) == true;
                var icon = s.IsSystemSounds ? null : AppIconLoader.GetIcon(s.GroupKey, s.IconPath);

                int existingIdx = -1;
                for (int j = 0; j < _rows.Count; j++)
                {
                    if (string.Equals(_rows[j].GroupKey, s.GroupKey, StringComparison.OrdinalIgnoreCase))
                    {
                        existingIdx = j;
                        break;
                    }
                }

                if (existingIdx >= 0)
                {
                    var row = _rows[existingIdx];
                    if (existingIdx != i) _rows.Move(existingIdx, i);
                    row.DisplayName = s.DisplayName;
                    row.IsMuted = s.IsMuted;
                    row.IsPinned = pinned;
                    row.AppIcon = icon;
                    row.CardPadding = padding;
                    if (!string.Equals(_draggingGroupKey, s.GroupKey, StringComparison.OrdinalIgnoreCase))
                        row.VolumePercent = s.VolumePercent;
                }
                else
                {
                    _rows.Insert(i, new MixerRow(s.GroupKey, s.DisplayName, s.VolumePercent, s.IsMuted, pinned, s.CanPin, icon, padding));
                }
            }
        }
        finally
        {
            _isSyncing = false;
        }
    }

    private void Pin_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: MixerRow row } || Vm is not { } vm) return;
        if (!row.CanPin) return;
        row.IsPinned = vm.ToggleAppVolumePin(row.GroupKey, row.DisplayName, row.VolumePercent, row.IsMuted);
        RefreshRows();
    }

    private void Mute_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: MixerRow row }) return;
        bool nextMuted = !row.IsMuted;
        Vm?.AppVolumeGuard?.BeginEditing(row.GroupKey);
        try
        {
            Sessions.SetGroupMute(row.GroupKey, nextMuted);
            row.IsMuted = nextMuted;
            Vm?.UpdatePinnedAppVolumeIfLocked(row.GroupKey, row.DisplayName, row.VolumePercent, nextMuted);
        }
        finally
        {
            Vm?.AppVolumeGuard?.EndEditing(row.GroupKey);
        }
    }

    private void Slider_DragStarted(object sender, DragStartedEventArgs e)
    {
        if (e.OriginalSource is not FrameworkElement { DataContext: MixerRow row }) return;
        StopDragging();
        _draggingGroupKey = row.GroupKey;
        Vm?.AppVolumeGuard?.BeginEditing(row.GroupKey);
    }

    private void StopDragging()
    {
        if (_draggingGroupKey is { } key)
        {
            _draggingGroupKey = null;
            Vm?.AppVolumeGuard?.EndEditing(key);
            if (_refreshAfterDrag && IsLoaded && IsVisible) RefreshRows();
        }
    }

    private void Slider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isSyncing) return;
        if (sender is not Slider { DataContext: MixerRow row }) return;
        int v = (int)Math.Round(e.NewValue);
        row.VolumePercent = v;
        Vm?.AppVolumeGuard?.BeginEditing(row.GroupKey);
        try
        {
            Sessions.SetGroupVolume(row.GroupKey, v);
            Vm?.UpdatePinnedAppVolumeIfLocked(row.GroupKey, row.DisplayName, v, row.IsMuted);
        }
        finally
        {
            if (!string.Equals(_draggingGroupKey, row.GroupKey, StringComparison.OrdinalIgnoreCase))
                Vm?.AppVolumeGuard?.EndEditing(row.GroupKey);
        }
    }

    internal sealed class MixerRow : INotifyPropertyChanged
    {
        private string _displayName;
        private int _volumePercent;
        private bool _isMuted;
        private bool _isPinned;
        private ImageSource? _appIcon;
        private Thickness _cardPadding;

        public MixerRow(string groupKey, string displayName, int volumePercent, bool isMuted, bool isPinned, bool canPin, ImageSource? appIcon, Thickness cardPadding)
        {
            GroupKey = groupKey;
            _displayName = displayName;
            _volumePercent = volumePercent;
            _isMuted = isMuted;
            _isPinned = isPinned;
            CanPin = canPin;
            _appIcon = appIcon;
            _cardPadding = cardPadding;
        }

        public string GroupKey { get; }
        public bool CanPin { get; }

        private double _heard;
        /// <summary>The length of the level bar, 0 to 1.</summary>
        public double Level { get; private set; }

        public void ShowPeak(float peak, bool reset = false)
        {
            _heard = reset ? 0 : AudioLevel.Next(_heard, peak);
            double level = MotionTokens.AnimationsEnabled ? _heard : AudioLevel.Still(_heard);
            if (level == Level) return;
            Level = level;
            OnPropertyChanged(nameof(Level));
        }

        public string DisplayName
        {
            get => _displayName;
            set
            {
                if (_displayName == value) return;
                _displayName = value;
                OnPropertyChanged(nameof(DisplayName));
                OnPropertyChanged(nameof(MuteAutomationName));
                OnPropertyChanged(nameof(PinAutomationName));
                OnPropertyChanged(nameof(SliderAutomationName));
            }
        }

        public int VolumePercent
        {
            get => _volumePercent;
            set
            {
                if (_volumePercent == value) return;
                _volumePercent = value;
                OnPropertyChanged(nameof(VolumePercent));
                OnPropertyChanged(nameof(VolumeText));
            }
        }

        public bool IsMuted
        {
            get => _isMuted;
            set
            {
                if (_isMuted == value) return;
                _isMuted = value;
                OnPropertyChanged(nameof(IsMuted));
                OnPropertyChanged(nameof(VolumeText));
                OnPropertyChanged(nameof(SpeakerGeometry));
                OnPropertyChanged(nameof(MuteToolTip));
                OnPropertyChanged(nameof(MuteAutomationName));
            }
        }

        public bool IsPinned
        {
            get => _isPinned;
            set
            {
                if (_isPinned == value) return;
                _isPinned = value;
                OnPropertyChanged(nameof(IsPinned));
                OnPropertyChanged(nameof(PinToolTip));
                OnPropertyChanged(nameof(PinAutomationName));
            }
        }

        public ImageSource? AppIcon
        {
            get => _appIcon;
            set
            {
                if (ReferenceEquals(_appIcon, value)) return;
                _appIcon = value;
                OnPropertyChanged(nameof(AppIcon));
                OnPropertyChanged(nameof(HasIcon));
            }
        }

        public Thickness CardPadding
        {
            get => _cardPadding;
            set
            {
                if (_cardPadding == value) return;
                _cardPadding = value;
                OnPropertyChanged(nameof(CardPadding));
            }
        }

        public bool HasIcon => _appIcon != null;
        public string VolumeText => _isMuted ? "Mute" : $"{_volumePercent}%";
        public Geometry SpeakerGeometry => _isMuted ? SpeakerMutedGeometry : SpeakerOnGeometry;
        public string MuteToolTip => _isMuted ? "Unmute" : "Mute";
        public string MuteAutomationName => _isMuted ? $"Unmute {_displayName}" : $"Mute {_displayName}";
        public string PinToolTip => !CanPin
            ? "Cannot lock this temporary audio session"
            : _isPinned
                ? "Locked across app restarts and audio outputs — click to unlock"
                : "Lock volume across app restarts and audio outputs";
        public string PinAutomationName => _isPinned ? $"Unlock {_displayName} volume" : $"Lock {_displayName} volume";
        public string SliderAutomationName => $"{_displayName} volume";

        public event PropertyChangedEventHandler? PropertyChanged;

        private void OnPropertyChanged(string propertyName) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
