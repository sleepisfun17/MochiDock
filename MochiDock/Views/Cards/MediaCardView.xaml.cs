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
    private bool _isDraggingMixerSlider;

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
        _mixerTimer.Tick += (_, _) => { if (MixerPanel.Visibility == Visibility.Visible && !_isDraggingMixerSlider) RefreshMixerRows(); };
        Loaded+=(_,_)=>{Detach();_owner=ViewModel;if(_owner!=null){_owner.PropertyChanged+=Changed;_owner.MediaPositionUpdated+=OnMediaPositionUpdated;}Sync();};
        Unloaded+=(_,_)=>{_mixerTimer.Stop();Cancel();Detach();};
        IsVisibleChanged+=(_,_)=>{if(IsVisible)Sync();else _mixerTimer.Stop();};
    }

    private void RetryLyrics_Click(object sender,RoutedEventArgs e) => MochiDock.Services.UiAsync.Fire(async () => {if(ViewModel!=null)await ViewModel.RetryLyricsAsync();}, "MediaCard");
    private void LyricsOffsetEarlier_Click(object sender,RoutedEventArgs e)=>ViewModel?.NudgeLyricsOffset(MochiDock.Core.LyricOffset.StepMs);
    private void LyricsOffsetLater_Click(object sender,RoutedEventArgs e)=>ViewModel?.NudgeLyricsOffset(-MochiDock.Core.LyricOffset.StepMs);
    private void LyricsOffsetReset_Click(object sender,System.Windows.Input.MouseButtonEventArgs e)=>ViewModel?.ResetLyricsOffset();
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
        MixerRowsPanel.Children.Clear();
        MixerEmptyText.Visibility = sessions.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        var sliderStyle = TryFindResource("ModernDarkSlider") as Style;
        var iconButtonStyle = (TryFindResource("IslandIconButton") ?? TryFindResource("ActionButton")) as Style;

        foreach (var s in sessions)
        {
            var row = new System.Windows.Controls.Grid { Margin = new Thickness(0, 2, 2, 4) };
            row.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new GridLength(86) });
            row.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new GridLength(32) });

            string key = s.GroupKey;
            bool muted = s.IsMuted;

            var iconPath = new System.Windows.Shapes.Path
            {
                Stretch = System.Windows.Media.Stretch.None,
                StrokeThickness = 1.45,
                StrokeStartLineCap = System.Windows.Media.PenLineCap.Round,
                StrokeEndLineCap = System.Windows.Media.PenLineCap.Round,
                StrokeLineJoin = System.Windows.Media.PenLineJoin.Round,
            };
            var iconCanvas = new System.Windows.Controls.Canvas { Width = 16, Height = 14 };
            iconCanvas.Children.Add(iconPath);
            var iconBox = new System.Windows.Controls.Viewbox
            {
                Width = 13,
                Height = 13,
                Stretch = System.Windows.Media.Stretch.Uniform,
                Child = iconCanvas,
            };

            var muteBtn = new System.Windows.Controls.Button
            {
                Content = iconBox,
                Width = 24,
                Height = 22,
                Padding = new Thickness(0),
                Margin = new Thickness(0, 0, 6, 0),
            };
            if (iconButtonStyle != null) muteBtn.Style = iconButtonStyle;
            System.Windows.Controls.Grid.SetColumn(muteBtn, 0);
            row.Children.Add(muteBtn);

            var nameTb = new System.Windows.Controls.TextBlock
            {
                Text = s.DisplayName,
                FontSize = 11,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = s.DisplayName,
                Margin = new Thickness(0, 0, 6, 0),
            };
            nameTb.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "IslandInkBrush");
            System.Windows.Controls.Grid.SetColumn(nameTb, 1);
            row.Children.Add(nameTb);

            var pctTb = new System.Windows.Controls.TextBlock
            {
                Text = $"{s.VolumePercent}%",
                FontSize = 10.5,
                TextAlignment = TextAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
            };
            pctTb.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "IslandMutedInkBrush");
            System.Windows.Controls.Grid.SetColumn(pctTb, 3);

            var slider = new System.Windows.Controls.Slider
            {
                Minimum = 0,
                Maximum = 100,
                Value = s.VolumePercent,
                IsSnapToTickEnabled = true,
                IsMoveToPointEnabled = true,
                TickFrequency = 1,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 4, 0),
            };
            if (sliderStyle != null) slider.Style = sliderStyle;
            slider.PreviewMouseLeftButtonDown += (_, _) => _isDraggingMixerSlider = true;
            slider.PreviewMouseLeftButtonUp += (_, _) => _isDraggingMixerSlider = false;
            slider.LostMouseCapture += (_, _) => _isDraggingMixerSlider = false;
            slider.PreviewMouseWheel += (_, args) =>
            {
                double step = args.Delta > 0 ? 5 : -5;
                slider.Value = Math.Clamp(slider.Value + step, 0, 100);
                args.Handled = true;
            };
            slider.ValueChanged += (_, args) =>
            {
                int v = (int)Math.Round(args.NewValue);
                pctTb.Text = $"{v}%";
                _audioSessions.SetGroupVolume(key, v);
            };
            System.Windows.Controls.Grid.SetColumn(slider, 2);
            row.Children.Add(slider);
            row.Children.Add(pctTb);

            void ApplyMuteVisual(bool isMuted)
            {
                iconPath.Data = isMuted ? SpeakerMutedGeometry : SpeakerOnGeometry;
                iconPath.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, isMuted ? "IslandRedBrush" : "IslandInkBrush");
                muteBtn.ToolTip = isMuted ? "Unmute" : "Mute";
                slider.Opacity = isMuted ? 0.45 : 1.0;
            }

            ApplyMuteVisual(muted);
            muteBtn.Click += (_, _) =>
            {
                muted = !muted;
                _audioSessions.SetGroupMute(key, muted);
                ApplyMuteVisual(muted);
            };

            MixerRowsPanel.Children.Add(row);
        }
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
