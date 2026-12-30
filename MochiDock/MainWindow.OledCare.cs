using System;
using System.Windows;
using System.Windows.Media.Animation;
using MochiDock.Core;
using MochiDock.Services;

namespace MochiDock;

/// <summary>
/// OLED care (Settings > Appearance, off by default): moves the compact pill a few device pixels every <see cref="OledCarePolicy.ShiftInterval"/>
/// and dims it after the chosen time without input. Only the compact container is touched (its own TranslateTransform and Opacity), so window
/// placement, auto-hide (DockVisualRoot opacity, RootVerticalTranslate) and dragging are unaffected. One dispatcher timer, stopped when the
/// feature is off and on close.
/// </summary>
public partial class MainWindow
{
    private System.Windows.Threading.DispatcherTimer? _oledCareTimer;
    private DateTime _oledNextShiftUtc;
    private int _oledShiftStep;
    private bool _oledDimmed;

    /// <summary>Starts or stops OLED care to match the settings; turning it off puts the pill back at full opacity on its home pixels.</summary>
    private void SyncOledCare()
    {
        if (_windowClosed) return;
        _settings = _viewModel.Settings ?? _settings;
        if (_settings.OledCareEnabled)
        {
            if (_oledCareTimer == null)
            {
                _oledCareTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                _oledCareTimer.Tick += OledCareTick;
                _oledNextShiftUtc = DateTime.UtcNow + OledCarePolicy.ShiftInterval;
                _oledCareTimer.Start();
            }
            OledCareTick(this, EventArgs.Empty);
        }
        else
        {
            StopOledCare();
        }
    }

    private void StopOledCare()
    {
        if (_oledCareTimer != null)
        {
            _oledCareTimer.Stop();
            _oledCareTimer.Tick -= OledCareTick;
            _oledCareTimer = null;
        }
        _oledShiftStep = 0;
        OledShiftTranslate.X = OledShiftTranslate.Y = 0;
        SetOledDimmed(false, animate: false);
    }

    private void OledCareTick(object? sender, EventArgs e)
    {
        if (_windowClosed || !_settings.OledCareEnabled) return;

        bool dockInUse = CompactContainer.IsMouseOver || ExpandedBorder.IsMouseOver || AgentsPopover.IsMouseOver || _viewModel.IsExpanded;
        bool noticeActive = _viewModel.IsNotificationInMainPill || _viewModel.IsPrayerArrivalVisible || _viewModel.IsPrayerReminderVisible
            || _viewModel.IsHardwareNoticeVisible || CapsuleResolutionOverlay.Visibility == Visibility.Visible;
        bool dim = OledCarePolicy.ShouldDim(true, _settings.OledDimAfterMinutes, UserIdleService.IdleTime(), dockInUse, noticeActive);
        SetOledDimmed(dim, animate: true);

        // Never move the pill under the cursor; the step waits for the next tick after the pointer leaves.
        var now = DateTime.UtcNow;
        if (now >= _oledNextShiftUtc && !dockInUse)
        {
            _oledNextShiftUtc = now + OledCarePolicy.ShiftInterval;
            _oledShiftStep++;
            ApplyOledShift();
        }
    }

    /// <summary>Applies the current shift step in whole device pixels (the transform sits inside the interface zoom and the display DPI).</summary>
    private void ApplyOledShift()
    {
        bool isNotch = string.Equals(_settings.DockStyle, "Notch", StringComparison.OrdinalIgnoreCase);
        var (px, py) = OledCarePolicy.ShiftForStep(_oledShiftStep, allowVertical: !isNotch);
        var (dpiX, dpiY) = MultiMonitorHelper.GetDpiScale(this);
        double zoom = _interfaceScale.Scale > 0 ? _interfaceScale.Scale : 1.0;
        OledShiftTranslate.X = px / (dpiX * zoom);
        OledShiftTranslate.Y = py / (dpiY * zoom);
    }

    private void SetOledDimmed(bool dimmed, bool animate)
    {
        if (_oledDimmed == dimmed && animate) return;
        _oledDimmed = dimmed;
        double target = dimmed ? OledCarePolicy.DimOpacity : 1.0;
        if (!animate || !SystemParameters.ClientAreaAnimation)
        {
            CompactContainer.BeginAnimation(OpacityProperty, null);
            CompactContainer.Opacity = target;
            return;
        }
        // Slow fade down so it is not distracting; quick fade back so the pill is readable as soon as the user returns.
        var fade = new DoubleAnimation(target, TimeSpan.FromMilliseconds(dimmed ? 1200 : 180)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut } };
        CompactContainer.BeginAnimation(OpacityProperty, fade);
    }
}
