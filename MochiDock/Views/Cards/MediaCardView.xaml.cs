using System.Windows;
using System.Windows.Input;
using MochiDock.ViewModels;
using UserControl = System.Windows.Controls.UserControl;

namespace MochiDock.Views.Cards;

public partial class MediaCardView : UserControl
{
    private bool _isDraggingSlider;
    private readonly MochiDock.Services.AudioSessionService _audioSessions = new();
    private readonly System.Windows.Threading.DispatcherTimer _mixerTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly System.Collections.ObjectModel.ObservableCollection<MixerSessionRow> _mixerRows = new();
    private bool _isDraggingMixerSlider;
    private bool _isSyncingMixerRows;

    private static readonly System.Windows.Media.Geometry SpeakerOnGeometry = CreateFrozenGeometry(
        "M2,5.5 L4.5,5.5 L8,2.5 L8,11.5 L4.5,8.5 L2,8.5 Z M10.2,4.8 A3.2,3.2 0 0 1 10.2,9.2 M12,3.1 A5.4,5.4 0 0 1 12,10.9");
    private static readonly System.Windows.Media.Geometry SpeakerMutedGeometry = CreateFrozenGeometry(
        "M2,5.5 L4.5,5.5 L8,2.5 L8,11.5 L4.5,8.5 L2,8.5 Z M10.2,5 L13.4,9 M13.4,5 L10.2,9");

    private static System.Windows.Media.Geometry CreateFrozenGeometry(string data)
    {
        var g = System.Windows.Media.Geometry.Parse(data);
        g.Freeze();
        return g;
    }

    public MediaCardView()
    {
        InitializeComponent();
        MixerRowsList.ItemsSource = _mixerRows;
        _mixerTimer.Tick += (_, _) => { if (MixerPanel.Visibility == Visibility.Visible && !_isDraggingMixerSlider) RefreshMixerRows(); };
        Loaded+=(_,_)=>{Detach();_owner=ViewModel;if(_owner!=null){_owner.PropertyChanged+=Changed;_owner.MediaPositionUpdated+=OnMediaPositionUpdated;}Sync();};
        Unloaded+=(_,_)=>{_mixerTimer.Stop();Cancel();Detach();};
        IsVisibleChanged+=(_,_)=>{if(IsVisible)Sync();else _mixerTimer.Stop();};
    }

    private void RetryLyrics_Click(object sender,RoutedEventArgs e) => MochiDock.Services.UiAsync.Fire(async () => {if(ViewModel!=null)await ViewModel.RetryLyricsAsync();}, "MediaCard");
    private void LyricsOffsetEarlier_Click(object sender,RoutedEventArgs e)=>ViewModel?.NudgeLyricsOffset(MochiDock.Core.LyricOffset.StepMs);
    private void LyricsOffsetLater_Click(object sender,RoutedEventArgs e)=>ViewModel?.NudgeLyricsOffset(-MochiDock.Core.LyricOffset.StepMs);
    private void LyricsOffsetReset_Click(object sender,RoutedEventArgs e)=>ViewModel?.ResetLyricsOffset();
    private MainViewModel? ViewModel => DataContext as MainViewModel;

    private void PlayPauseButton_Click(object sender, RoutedEventArgs e) => MochiDock.Services.UiAsync.Fire(async () =>
    {
        if (ViewModel != null) await ViewModel.TogglePlayPauseAsync();
    }, "MediaCard");

    private void ClearMediaButton_Click(object sender, RoutedEventArgs e) => ViewModel?.ClearMedia();

    private void PrevButton_Click(object sender, RoutedEventArgs e) => MochiDock.Services.UiAsync.Fire(async () =>
    {
        if (ViewModel != null) await ViewModel.SkipPreviousAsync();
    }, "MediaCard");

    private void NextButton_Click(object sender, RoutedEventArgs e) => MochiDock.Services.UiAsync.Fire(async () =>
    {
        if (ViewModel != null) await ViewModel.SkipNextAsync();
    }, "MediaCard");

    private void AudioSwitch_Click(object sender, RoutedEventArgs e)
    {
        ViewModel?.SwitchNextAudioDevice();
        if (MixerPanel.Visibility == Visibility.Visible) RefreshMixerRows();
    }

    private void MixerToggle_Click(object sender, RoutedEventArgs e)
    {
        bool open = MixerPanel.Visibility != Visibility.Visible;
        MixerPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        LyricsPanel.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
        if (ViewModel != null) ViewModel.IsMediaMixerOpen = open;
        if (open)
        {
            RefreshMixerRows();
            _mixerTimer.Start();
        }
        else
        {
            _mixerTimer.Stop();
        }
    }

    private void MixerRefresh_Click(object sender, RoutedEventArgs e) => RefreshMixerRows();

    private void RefreshMixerRows()
    {
        var sessions = _audioSessions.GetSessions();
        if (ViewModel != null) ViewModel.MediaMixerSessionCount = sessions.Count;
        MixerEmptyText.Visibility = sessions.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        var activeKeys = new HashSet<string>(sessions.Count, StringComparer.Ordinal);
        foreach (var s in sessions) activeKeys.Add(s.GroupKey);

        for (int i = _mixerRows.Count - 1; i >= 0; i--)
        {
            if (!activeKeys.Contains(_mixerRows[i].GroupKey))
                _mixerRows.RemoveAt(i);
        }

        _isSyncingMixerRows = true;
        try
        {
            for (int i = 0; i < sessions.Count; i++)
            {
                var s = sessions[i];
                int existingIdx = -1;
                for (int j = 0; j < _mixerRows.Count; j++)
                {
                    if (string.Equals(_mixerRows[j].GroupKey, s.GroupKey, StringComparison.Ordinal))
                    {
                        existingIdx = j;
                        break;
                    }
                }

                if (existingIdx >= 0)
                {
                    var row = _mixerRows[existingIdx];
                    if (existingIdx != i) _mixerRows.Move(existingIdx, i);
                    row.DisplayName = s.DisplayName;
                    row.IsMuted = s.IsMuted;
                    if (!_isDraggingMixerSlider) row.VolumePercent = s.VolumePercent;
                }
                else
                {
                    _mixerRows.Insert(i, new MixerSessionRow(s.GroupKey, s.DisplayName, s.VolumePercent, s.IsMuted));
                }
            }
        }
        finally
        {
            _isSyncingMixerRows = false;
        }
    }

    private void MixerMute_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: MixerSessionRow row })
        {
            bool nextMuted = !row.IsMuted;
            _audioSessions.SetGroupMute(row.GroupKey, nextMuted);
            row.IsMuted = nextMuted;
        }
    }

    private void MixerSlider_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) => _isDraggingMixerSlider = true;
    private void MixerSlider_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e) => _isDraggingMixerSlider = false;
    private void MixerSlider_LostMouseCapture(object sender, System.Windows.Input.MouseEventArgs e) => _isDraggingMixerSlider = false;

    private void MixerSlider_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is System.Windows.Controls.Slider slider)
        {
            double step = e.Delta > 0 ? 5 : -5;
            slider.Value = Math.Clamp(slider.Value + step, 0, 100);
            e.Handled = true;
        }
    }

    private void MixerSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isSyncingMixerRows) return;
        if (sender is System.Windows.Controls.Slider { DataContext: MixerSessionRow row })
        {
            int v = (int)Math.Round(e.NewValue);
            row.VolumePercent = v;
            _audioSessions.SetGroupVolume(row.GroupKey, v);
        }
    }

    private sealed class MixerSessionRow : System.ComponentModel.INotifyPropertyChanged
    {
        private string _displayName;
        private int _volumePercent;
        private bool _isMuted;

        public MixerSessionRow(string groupKey, string displayName, int volumePercent, bool isMuted)
        {
            GroupKey = groupKey;
            _displayName = displayName;
            _volumePercent = volumePercent;
            _isMuted = isMuted;
        }

        public string GroupKey { get; }

        public string DisplayName
        {
            get => _displayName;
            set
            {
                if (_displayName == value) return;
                _displayName = value;
                OnPropertyChanged(nameof(DisplayName));
                OnPropertyChanged(nameof(MuteAutomationName));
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
                OnPropertyChanged(nameof(SpeakerGeometry));
                OnPropertyChanged(nameof(MuteToolTip));
                OnPropertyChanged(nameof(MuteAutomationName));
            }
        }

        public string VolumeText => $"{_volumePercent}%";
        public System.Windows.Media.Geometry SpeakerGeometry => _isMuted ? SpeakerMutedGeometry : SpeakerOnGeometry;
        public string MuteToolTip => _isMuted ? "Unmute" : "Mute";
        public string MuteAutomationName => _isMuted ? $"Unmute {_displayName}" : $"Mute {_displayName}";

        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

        private void OnPropertyChanged(string propertyName) =>
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(propertyName));
    }

    // Right-click lists every active output (the current one ticked) so one can be chosen directly instead of cycling.
    private void AudioSwitch_RightClick(object sender, MouseButtonEventArgs e)
    {
        if (ViewModel == null || sender is not System.Windows.Controls.Button button) return;
        e.Handled = true;
        var devices = ViewModel.GetAudioDevices();
        if (devices.Count == 0) return;

        var menu = new System.Windows.Controls.ContextMenu
        {
            Style = (Style)FindResource("ModernTrayMenuStyle"),
            PlacementTarget = button,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Top,
        };
        var itemStyle = (Style)FindResource("ModernTrayMenuItemStyle");
        foreach (var device in devices)
        {
            var item = new System.Windows.Controls.MenuItem { Header = device.Name, IsCheckable = false, IsChecked = device.IsDefault, Style = itemStyle };
            string id = device.Id;
            item.Click += (s, args) => ViewModel?.SelectAudioDevice(id);
            menu.Items.Add(item);
        }
        menu.Items.Add(new System.Windows.Controls.Separator { Style = (Style)FindResource("ModernTraySeparatorStyle") });
        var chooseItem = new System.Windows.Controls.MenuItem { Header = "Choose cycle devices…", Style = itemStyle };
        chooseItem.Click += (_, _) => App.OpenSettings(MochiDock.Core.SettingsSections.Music);
        menu.Items.Add(chooseItem);
        menu.IsOpen = true;
    }

    private void MediaCard_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (ViewModel == null) return;
        if (MixerPanel.Visibility == Visibility.Visible && IsInsideMixerPanel(e.OriginalSource as DependencyObject))
            return;
        e.Handled = true;
        float delta = e.Delta > 0 ? 2f : -2f;
        ViewModel.AdjustMasterVolume(delta);
    }

    private bool IsInsideMixerPanel(DependencyObject? source)
    {
        while (source != null)
        {
            if (ReferenceEquals(source, MixerPanel)) return true;
            source = System.Windows.Media.VisualTreeHelper.GetParent(source);
        }
        return false;
    }


    private MainViewModel? _owner;
    private string _track="";
    private long _commandGeneration;
    private void Detach(){if(_owner!=null){_owner.PropertyChanged-=Changed;_owner.MediaPositionUpdated-=OnMediaPositionUpdated;}_owner=null;}
    private void Changed(object? s,System.ComponentModel.PropertyChangedEventArgs e){if(e.PropertyName==nameof(MainViewModel.CurrentMedia))Sync();}
    private void OnMediaPositionUpdated(){if(IsVisible)Sync();}
    private string Identity=>ViewModel==null?"":MochiDock.Services.LrclibService.CreateIdentity(ViewModel.CurrentMedia.SessionIdentity,ViewModel.CurrentMedia.Title,ViewModel.CurrentMedia.Artist,ViewModel.CurrentMedia.Album,ViewModel.CurrentMedia.Duration.TotalSeconds).Key;
    private void Sync(){if(ViewModel==null)return;if(_track!=Identity){_track=Identity;Cancel();SeekErrorText.Text="";}if(!_isDraggingSlider){TrackSlider.SetCurrentValue(System.Windows.Controls.Slider.ValueProperty,ViewModel.CurrentMedia.Position.TotalSeconds);SeekPositionLabel.Text=ViewModel.CurrentMedia.Position.ToString(@"m\:ss");}}
    private void Preview(){SeekPositionLabel.Text=TimeSpan.FromSeconds(TrackSlider.Value).ToString(@"m\:ss");}
    private void Cancel(){_commandGeneration++;_isDraggingSlider=false;if(System.Windows.Input.Mouse.Captured is System.Windows.Controls.Primitives.Thumb thumb && thumb.IsDragging)thumb.CancelDrag();if(TrackSlider.IsMouseCaptured)TrackSlider.ReleaseMouseCapture();}
    private void Seek_DragStarted(object s,System.Windows.Controls.Primitives.DragStartedEventArgs e){_isDraggingSlider=true;SeekErrorText.Text="";}
    private void Seek_DragCompleted(object s,System.Windows.Controls.Primitives.DragCompletedEventArgs e) => MochiDock.Services.UiAsync.Fire(async () => {if(e.Canceled){Cancel();Sync();return;}await Commit();}, "MediaCard");
    private async Task Commit(){if(!_isDraggingSlider||ViewModel==null)return;_isDraggingSlider=false;if(TrackSlider.IsMouseCaptured)TrackSlider.ReleaseMouseCapture();var identity=Identity;var target=TrackSlider.Value;var command=++_commandGeneration;try{var result=await ViewModel.SeekMediaAsync(target);if(identity!=Identity||command!=_commandGeneration)return;SeekErrorText.Text=result is MochiDock.Core.MediaSeekResult.Accepted or MochiDock.Core.MediaSeekResult.Cancelled?"":$"Seek {result.ToString().ToLowerInvariant()}. Try again in Spotify.";Sync();}finally{}}
    private void TrackSlider_PreviewMouseDown(object s,MouseButtonEventArgs e){
        if(e.ChangedButton!=MouseButton.Left||!TrackSlider.IsEnabled)return;
        var node=e.OriginalSource as DependencyObject;while(node!=null){if(node is System.Windows.Controls.Primitives.Thumb)return;node=System.Windows.Media.VisualTreeHelper.GetParent(node);}
        _isDraggingSlider=true;SeekErrorText.Text="";TrackSlider.CaptureMouse();Move(e.GetPosition(TrackSlider).X);e.Handled=true;
    }
    private void Move(double x){TrackSlider.SetCurrentValue(System.Windows.Controls.Slider.ValueProperty,Math.Clamp(x/Math.Max(1,TrackSlider.ActualWidth),0,1)*TrackSlider.Maximum);Preview();}
    private void TrackSlider_Move(object s,System.Windows.Input.MouseEventArgs e){if(_isDraggingSlider&&TrackSlider.IsMouseCaptured)Move(e.GetPosition(TrackSlider).X);else if(_isDraggingSlider)Preview();}
    private void TrackSlider_PreviewMouseUp(object s,MouseButtonEventArgs e) => MochiDock.Services.UiAsync.Fire(async () => {if(TrackSlider.IsMouseCaptured){e.Handled=true;await Commit();}}, "MediaCard");
    private void TrackSlider_LostCapture(object s,System.Windows.Input.MouseEventArgs e){if(TrackSlider.IsMouseCaptured||e.OriginalSource is System.Windows.Controls.Primitives.Thumb)return;if(_isDraggingSlider){Cancel();Sync();}}
    private void TrackSlider_KeyDown(object s,System.Windows.Input.KeyEventArgs e) => MochiDock.Services.UiAsync.Fire(async () => {if(e.Key==Key.Escape){Cancel();Sync();e.Handled=true;return;}if(!TrackSlider.IsEnabled)return;double? target=e.Key switch{Key.Home=>0,Key.End=>TrackSlider.Maximum,Key.Left=>TrackSlider.Value-5,Key.Right=>TrackSlider.Value+5,_=>null};if(target==null)return;_isDraggingSlider=true;TrackSlider.SetCurrentValue(System.Windows.Controls.Slider.ValueProperty,Math.Clamp(target.Value,0,TrackSlider.Maximum));e.Handled=true;await Commit();}, "MediaCard");
}
