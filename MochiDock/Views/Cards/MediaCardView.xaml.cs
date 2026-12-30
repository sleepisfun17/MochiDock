using System.Windows;
using System.Windows.Input;
using MochiDock.ViewModels;
using UserControl = System.Windows.Controls.UserControl;

namespace MochiDock.Views.Cards;

public partial class MediaCardView : UserControl
{
    private bool _isDraggingSlider;

    public MediaCardView()
    {
        InitializeComponent();
        AppVolumeMixer.SessionCountChanged += count => { if (ViewModel != null) ViewModel.MediaMixerSessionCount = count; };
        Loaded+=(_,_)=>{Detach();_owner=ViewModel;if(_owner!=null){_owner.PropertyChanged+=Changed;_owner.MediaPositionUpdated+=OnMediaPositionUpdated;}Sync();};
        Unloaded+=(_,_)=>{Cancel();Detach();};
        IsVisibleChanged+=(_,_)=>{if(IsVisible)Sync();};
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
        if (MixerPanel.Visibility == Visibility.Visible) AppVolumeMixer.RefreshRows();
    }

    private void MixerToggle_Click(object sender, RoutedEventArgs e)
    {
        bool open = MixerPanel.Visibility != Visibility.Visible;
        MixerPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        LyricsPanel.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
        if (ViewModel != null) ViewModel.IsMediaMixerOpen = open;
        if (open) AppVolumeMixer.RefreshRows();
    }

    private void MixerRefresh_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button button)
            MochiDock.Services.UiAsync.Fire(() => MochiDock.Controls.RefreshFeedback.RunAsync(button, () => { AppVolumeMixer.RefreshRows(); return Task.CompletedTask; }), "MediaCard");
        else
            AppVolumeMixer.RefreshRows();
    }

    // Right-click lists every active output (the current one ticked) so one can be chosen directly instead of cycling.
    private void AudioPicker_Requested(object? sender, FrameworkElement anchor)
    {
        if (ViewModel == null) return;
        MochiDock.Controls.AudioDevicePickerMenu.Show(anchor, ViewModel, System.Windows.Controls.Primitives.PlacementMode.Top,
            () => { if (MixerPanel.Visibility == Visibility.Visible) AppVolumeMixer.RefreshRows(); });
    }

    private void MediaCard_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (ViewModel == null) return;
        if (MixerPanel.Visibility == Visibility.Visible && IsInsideMixerPanel(e.OriginalSource as DependencyObject))
            return;
        e.Handled = true;
        float step = ViewModel.VolumeScrollStep;
        float delta = e.Delta > 0 ? step : -step;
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
