using System.Windows.Media;
using MochiDock.Controls;
using MochiDock.Core;

namespace MochiDock.ViewModels;

public partial class MainViewModel
{
    private bool _batterySaverOn;
    private bool _isLowResourceMode;

    /// <summary>User-chosen performance profile ("Auto", "Normal", or "LowResource").</summary>
    public PerformanceMode PerformanceMode
    {
        get => PerformancePolicy.ParseMode(_settings.PerformanceMode);
        set
        {
            string serialized = value.ToString();
            if (string.Equals(_settings.PerformanceMode, serialized, StringComparison.OrdinalIgnoreCase)) return;
            UpdateSettings(x => x.PerformanceMode = serialized);
            OnPropertyChanged();
            RefreshPerformanceMode();
        }
    }

    /// <summary>Whether Low-Resource Mode is currently active (explicitly enabled, or Auto + Battery Saver / tier-0/1 GPU).</summary>
    public bool IsLowResourceMode
    {
        get => _isLowResourceMode;
        private set
        {
            if (_isLowResourceMode == value) return;
            _isLowResourceMode = value;
            MotionPause.SetLowResource(value);
            OnPropertyChanged();
        }
    }

    /// <summary>Re-evaluates Low-Resource Mode from the current setting, Windows Battery Saver state, and WPF render tier.</summary>
    public void RefreshPerformanceMode(bool? batterySaverOverride = null)
    {
        _batterySaverOn = batterySaverOverride ?? (Services.BatteryStatus.ReadDetailed()?.BatterySaver ?? _batterySaverOn);
        int renderTier = RenderCapability.Tier >> 16;
        IsLowResourceMode = PerformancePolicy.IsLowResource(PerformanceMode, _batterySaverOn, renderTier);
    }

    /// <summary>Sets how often the playback position moves on. The collapsed capsule shows the synced lyric line, so it still needs the clock.</summary>
    internal void SyncMediaTimeline() =>
        _mediaService?.SetTimelineInterval(PerformancePolicy.MediaTimelineInterval(
            _isExpanded && _activeCardType == IslandCardType.Media, HasLyrics && !_wasGaming));
}
