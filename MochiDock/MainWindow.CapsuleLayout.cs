using System.Windows;
using System.Windows.Media.Animation;
using MochiDock.Services;
using MochiDock.ViewModels;

namespace MochiDock;

public partial class MainWindow
{
    private (double width, double height) GetCardDimensions(IslandCardType cardType)
    {
        var (w, h) = cardType switch
        {
            IslandCardType.WhatsApp => (_viewModel.WhatsApp.Messages.Count > 1 ? (620, 340) : (620, 295)),
            IslandCardType.Discord => (620, 230),
            IslandCardType.Apps => (620, 230),
            IslandCardType.Settings => (620, 400),
            IslandCardType.Hardware => (620, 345),
            IslandCardType.Today => (620, 360 + (_viewModel.TodayHasPages ? Views.Cards.TodayCardView.PageSwitchHeight : 0)),
            IslandCardType.FxRates => (620, 360),
            IslandCardType.AiUsage => (620, AiUsageCardHeight()),
            IslandCardType.Script => (620, 300),
            IslandCardType.Downloads => (620, 350),
            IslandCardType.Countdowns => (620, 340),
            IslandCardType.Week => (620, 330),
            IslandCardType.Room => (620, 330),
            IslandCardType.Games => (620, 340),
            IslandCardType.QuickControls => (620, _viewModel.EnabledScenes.Count > 0 ? 401 : 365),   // the row of scenes + audio output switcher
            IslandCardType.Email => (620, EmailCardHeight()),
            IslandCardType.Media => (620, MochiDock.Core.AudioMixer.PreferredCardHeight(_viewModel.IsMediaMixerOpen, _viewModel.MediaMixerSessionCount)),
            IslandCardType.Summary => (620, _viewModel.HasSummaryLines ? 350 : 250),
            IslandCardType.Weather => (620, MochiDock.Views.Cards.WeatherCardView.DockHeight),
            IslandCardType.Pomodoro => (620, MochiDock.Core.QuickTimers.CardHeight(_viewModel.TimerCount)),
            IslandCardType.Prayer => (620, PrayerCardHeight()),
            IslandCardType.FileShelf => (620, 410),
            IslandCardType.Clipboard => (620, 360),
            _ => (620, 200)
        };
        h += BannerAllowance();
        double scale = _interfaceScale.Scale > 0 ? _interfaceScale.Scale : 1.0;
        if (Height > 0) h = Math.Min(h, Math.Max(160, (Height / scale) - 4));
        return (w, h);
    }

    // Room for top banners above the card (welcome banner and/or update banner). Each follows its own visibility so cards never clip.
    private double BannerAllowance()
    {
        double extra = 0;
        if (FirstRunWelcomeBanner is { Visibility: Visibility.Visible } welcome)
        {
            double measured = welcome.ActualHeight > 0 ? welcome.ActualHeight + welcome.Margin.Top + welcome.Margin.Bottom : 0;
            extra += Math.Max(58, Math.Ceiling(measured));
        }
        if (UpdateBanner is { Visibility: Visibility.Visible } update)
        {
            double measured = update.ActualHeight > 0 ? update.ActualHeight + update.Margin.Top + update.Margin.Bottom : 0;
            extra += Math.Max(44, Math.Ceiling(measured));
        }
        if (WhatsNewBanner is { Visibility: Visibility.Visible } whatsNew)
        {
            double measured = whatsNew.ActualHeight > 0 ? whatsNew.ActualHeight + whatsNew.Margin.Top + whatsNew.Margin.Bottom : 0;
            extra += Math.Max(78, Math.Ceiling(measured));
        }
        return extra;
    }

    private void SyncWindowHeightForBanners()
    {
        double scale = _interfaceScale.Scale > 0 ? _interfaceScale.Scale : 1.0;
        double targetHeight = (BaseWindowHeight + BannerAllowance()) * scale;
        var targetScreen = MultiMonitorHelper.GetTargetScreen(_settings?.TargetMonitor);
        if (targetScreen != null && targetScreen.WorkingArea.Height > 0)
        {
            var (_, dpiY) = MultiMonitorHelper.GetDpiScale(targetScreen, this);
            targetHeight = ComputeWindowHeightForBanners(targetScreen, dpiY, scale);
        }
        if (Math.Abs(Height - targetHeight) > 0.5) Height = targetHeight;
    }

    private void ResizeForBanners()
    {
        if (_windowClosed || !_viewModel.IsExpanded || ExpandedBorder.Visibility != Visibility.Visible) return;
        SyncWindowHeightForBanners();
        var (w, h) = GetCardDimensions(_viewModel.ActiveCardType);
        if (Math.Abs(ExpandedBorder.ActualHeight - h) > 0.5) AnimateExpandedDimensions(w, h);
    }

    private double MeasurePrayerArrivalWidth()
    {
        string title = _viewModel?.PrayerArrivalTitle ?? "";
        string subtitle = _viewModel?.PrayerArrivalSubtitle ?? "";
        var fontFamily = (System.Windows.Media.FontFamily)(TryFindResource("IslandUiFont") ?? CapsuleResolutionText.FontFamily);
        var titleWeight = (FontWeight)(TryFindResource("IslandPrimaryReadingWeight") ?? FontWeights.SemiBold);
        var subWeight = (FontWeight)(TryFindResource("IslandSmallLabelWeight") ?? FontWeights.Medium);
        double dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this).PixelsPerDip;
        if (dpi <= 0) dpi = 1.0;

        var titleTypeface = new System.Windows.Media.Typeface(fontFamily, FontStyles.Normal, titleWeight, FontStretches.Normal);
        var titleFormatted = new System.Windows.Media.FormattedText(
            title,
            System.Globalization.CultureInfo.CurrentUICulture,
            System.Windows.FlowDirection.LeftToRight,
            titleTypeface,
            13.0,
            System.Windows.Media.Brushes.Black,
            dpi);

        var subTypeface = new System.Windows.Media.Typeface(fontFamily, FontStyles.Normal, subWeight, FontStretches.Normal);
        var subFormatted = new System.Windows.Media.FormattedText(
            subtitle,
            System.Globalization.CultureInfo.CurrentUICulture,
            System.Windows.FlowDirection.LeftToRight,
            subTypeface,
            11.0,
            System.Windows.Media.Brushes.Black,
            dpi);

        double textWidth = Math.Max(titleFormatted.WidthIncludingTrailingWhitespace, subFormatted.WidthIncludingTrailingWhitespace);
        // Mascot (26 DIPs) + overlay badge margin (14 DIPs) = 40 DIPs when visible.
        // CapsulePrayerArrivalOverlay left margin (14 DIPs) + right corner-safe margin (24 DIPs) = 38 DIPs.
        bool showMascot = _viewModel?.ShowMascot ?? true;
        double chrome = showMascot ? 78 : 38;
        double minWidth = showMascot ? 180 : 140;
        return Math.Clamp(Math.Ceiling(textWidth + chrome), minWidth, 560);
    }

    private double GetCurrentCompactTargetHeight()
    {
        if (_viewModel == null) return 36.0;
        if (UseCompactGamingReadout()) return 32.0;
        if (_viewModel.IsPrayerArrivalVisible) return 48.0;
        if (_viewModel.IsStatsShownInCapsule) return 48.0;
        if (_viewModel.HasCompactLyricRomaji) return 48.0;
        if (_viewModel.IsHardwareNoticeVisible) return 48.0;
        if (_viewModel.IsNotificationInMainPill) return 48.0; // Notification capsule height = 48 DIPs
        return 36.0;
    }

    private double GetCurrentCompactTargetWidth() => CompactWidthWithoutAgents() + MeasureAgentsSlot().Extra;

    private double CompactWidthWithoutAgents()
    {
        if (_isAdjustingVolume) return 240.0;
        if (CapsuleResolutionOverlay.Visibility == Visibility.Visible) return _lastResolutionNoticeWidth;
        if (CapsulePowerOverlay.Visibility == Visibility.Visible && !_viewModel.IsPrayerArrivalVisible) return _lastPowerNoticeWidth;
        if (UseCompactGamingReadout())
        {
            GamingCapsuleContent.Measure(new System.Windows.Size(double.PositiveInfinity, 32));
            // The chrome border eats into the inner width, so add it: the content (with its own 12-DIP margins) then fits without clipping.
            return Math.Ceiling(GamingCapsuleContent.DesiredSize.Width + CompactPillBorder.BorderThickness.Left + CompactPillBorder.BorderThickness.Right);
        }
        if (_viewModel.IsPrayerArrivalVisible)
        {
            return MeasurePrayerArrivalWidth();
        }
        if (_viewModel.IsPrayerReminderVisible) return PrayerReminderContent.MeasureCapsuleWidth();
        if (_viewModel.IsHardwareNoticeVisible) return CapsuleNoticeContent.MeasureCapsuleWidth();
        if (_viewModel.IsStatsShownInCapsule)
        {
            // Gaming Mode displays FPS + CPU + GPU + optional right-aligned weather
            bool hasWeather = _viewModel.IsWeatherInGamingReadout;
            if (_viewModel.CompactCapsuleIconType == "Gaming")
            {
                return hasWeather ? 460 : 380;
            }
            return hasWeather ? 435 : 360;
        }

        bool showMascot = _viewModel.ShowMascot;
        double mascotSaved = showMascot ? 0 : (48 - NoMascotLeftEdge);

        if (_viewModel.IsNotificationInMainPill)
        {
            // Scale notification capsule cleanly (280px to 340px)
            // Capped at 340px so it never overlaps the far-right close [X] button area (X ~ 480px)
            int textLen = _viewModel.CompactCapsuleText.Split('\n').Max(l => l.Length);
            int baseWidth = textLen <= 15 ? 280 : (textLen <= 30 ? 315 : 340);
            if (_viewModel.ShowRotationPosition) baseWidth += 22; // Room for 1/3 badge
            return Math.Max(240, Math.Min(350, baseWidth) - mascotSaved);
        }

        if (_viewModel.IsMinimalDotActive) return 54.0;

        if (_viewModel.HasCompactLyricRomaji) return 380; // Two-line lyric with its romaji (Col 0 holds mascot or mini album art)
        if (_viewModel.CurrentMedia.IsPlaying) return 340; // Generous width for song titles & smooth marquee (Col 0 holds mascot or mini album art)
        if (MeasureClockWeatherLayout() is { } clockWeather) return clockWeather.PillWidth;
        // Focus + weather: Mochi (or rim padding when hidden), the timer, then the tomato and the weather.
        if (_viewModel.IsBothPomodoroAndWeatherInMainPill) return MochiDock.Core.CapsuleWidths.ForCenteredText(showMascot ? FocusWeatherSideColumn : NoMascotLeftEdge, FocusWeatherSideColumn, MeasureCapsuleText(FocusTimerSample), TickerChrome);
        // Sized to its text: at the resting width only the first few characters of the title showed, with no time left.
        if (_viewModel.IsMeetingInMainPill) return MochiDock.Core.CapsuleWidths.ForMeeting(MeasureCapsuleText(_viewModel.CompactCapsuleText), showMascot);
        if (_viewModel.IsWeatherInMainPill) return 195 - mascotSaved; // weather without the clock layout measured yet (the badge not laid out)
        if (_viewModel.IsPomodoroInMainPill) return 260 - mascotSaved; // Focus timer pill
        return showMascot
            ? MochiDock.Core.CapsuleWidths.ForClock(MeasureCapsuleText(_viewModel.CompactCapsuleText), TickerChrome) // [ Mascot  11:13 ]
            : Math.Max(78, Math.Ceiling(MeasureCapsuleText(_viewModel.CompactCapsuleText) + (NoMascotLeftEdge + (_viewModel.IsMicMutedIconVisible ? MicIconWidth : 0)) * 2 + 12));
    }

    private const double MicIconWidth = 16;   // with its margin

    private const double NoMascotLeftEdge = 14;

    // The side columns' width while the focus timer and the weather share the capsule (the IsBothPomodoroAndWeatherInMainPill
    // triggers of PillCol0 and PillCol2 in MainWindow.xaml), the ticker's 4 + 4 margin plus the border, and the widest timer text
    // (tabular digits: every "mm:ss" is as wide as this one, so the capsule does not twitch each second).
    private const double FocusWeatherSideColumn = 102;
    private const double TickerChrome = 14;
    private const string FocusTimerSample = "00:00 · Paused";

    private double MeasureCapsuleText(string text) =>
        MochiDock.Controls.CapsuleClockWeatherArranger.MeasureTextWidth(CapsuleMarquee, string.IsNullOrEmpty(text) ? " " : text.Split('\n')[0]);

    // The resting capsule with weather: [Mochi] clock [weather]. Either the clock is exactly centred with Mochi and the weather at the edges,
    // or the three items are evenly spaced (Settings > Capsule, CapsuleClockLayout). The widths are measured, so the clock is never
    // clipped and any temperature fits.
    private bool IsClockWeatherPill() =>
        !_viewModel.IsMinimalDotActive &&
        (_viewModel.IsWeatherInMainPill || _viewModel.IsPrayerBesideClock) && !_viewModel.IsPomodoroInMainPill && !_viewModel.CurrentMedia.IsPlaying &&
        !_viewModel.HasCompactLyricRomaji && !_viewModel.IsStatsShownInCapsule && !_viewModel.IsHardwareNoticeVisible &&
        !_viewModel.IsPrayerReminderVisible && !_viewModel.IsPrayerArrivalVisible && !_viewModel.IsNotificationInMainPill &&
        !UseCompactGamingReadout() && !string.IsNullOrEmpty(_viewModel.CompactCapsuleText) && _viewModel.CompactCapsuleText == _viewModel.CurrentTimeText;

    // The badge beside the resting clock: the weather, or the next prayer when weather is not in the capsule.
    private FrameworkElement ClockSideBadge => _viewModel.IsWeatherInMainPill ? PillWeatherBadge : PillPrayerBadge;

    private MochiDock.Core.CapsuleClockLayoutResult? MeasureClockWeatherLayout() =>
        _viewModel != null && IsClockWeatherPill()
            ? MochiDock.Controls.CapsuleClockWeatherArranger.Measure(CapsuleMarquee, _viewModel.CompactCapsuleText, PillMascotHost, ClockSideBadge,
                CompactPillBorder.BorderThickness.Left + CompactPillBorder.BorderThickness.Right,
                MochiDock.Core.CapsuleClockLayout.Parse(_viewModel.Settings.CapsuleClockLayout),
                hasLeftItemOverride: _viewModel.ShowMascot)
            : null;

    private void ApplyClockWeatherLayout()
    {
        if (MeasureClockWeatherLayout() is { } layout)
        {
            MochiDock.Controls.CapsuleClockWeatherArranger.Apply(layout, PillCol0, PillCol2, PillMascotHost, PillRightAnchors, ClockSideBadge, PillTickerContent);
            return;
        }
        MochiDock.Controls.CapsuleClockWeatherArranger.Reset(PillCol0, PillCol2, PillMascotHost, PillRightAnchors, PillTickerContent);
        if (_viewModel != null && !_viewModel.ShowMascot && !_viewModel.IsAudioWaveformVisible && !_viewModel.IsMinimalDotActive && !_viewModel.IsPrayerReminderVisible)
        {
            // The muted-microphone icon needs room on the right; the same on the left keeps the clock in the middle.
            double edge = NoMascotLeftEdge + (_viewModel.IsRestingClockPill && _viewModel.IsMicMutedIconVisible ? MicIconWidth : 0);
            PillCol0.Width = new GridLength(edge);
            if (_viewModel.IsRestingClockPill)
                PillCol2.Width = new GridLength(edge);
        }
    }

    private bool _gamingPillShown;
    // When the slide into the gaming readout ends; until then live updates re-aim the animation instead of snapping.
    private DateTime _gamingEntryEndsUtc;
    private void UpdateCompactPillDimensions()
    {
        bool gaming = UseCompactGamingReadout();
        var s = _viewModel.Settings;
        CompactGamingReadout.ShowPing(s.ShowPingInGameCapsule ? _viewModel.HardwareStats.NetworkPingMs : null);
        CompactGamingReadout.Update(
            _viewModel.HardwareStats,
            _viewModel.IsWeatherInGamingReadout ? _viewModel.WeatherInfo : null,
            new MochiDock.Core.TemperatureThresholds(s.CpuTempWarmThreshold, s.CpuTempHotThreshold, s.GpuTempWarmThreshold, s.GpuTempHotThreshold));

        string gamingNotice = gaming ? (_viewModel.GamingCapsuleNotice ?? "").ReplaceLineEndings(" ") : "";
        CompactGamingNotice.Text = gamingNotice;
        CompactGamingNotice.Visibility = gamingNotice.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        CompactGamingReadout.Visibility = gamingNotice.Length > 0 ? Visibility.Collapsed : Visibility.Visible;

        if (_isAdjustingVolume)
        {
            GamingCapsuleContent.Visibility = Visibility.Collapsed;
            PillNormalContent.Visibility = Visibility.Collapsed;
            CapsuleResolutionOverlay.Visibility = Visibility.Collapsed;
            CapsulePrayerArrivalOverlay.Visibility = Visibility.Collapsed;
            CapsulePowerOverlay.Visibility = Visibility.Collapsed;
            CapsuleVolumeOverlay.Visibility = Visibility.Visible;
        }
        else if (CapsuleResolutionOverlay.Visibility == Visibility.Visible)
        {
            GamingCapsuleContent.Visibility = Visibility.Collapsed;
            PillNormalContent.Visibility = Visibility.Collapsed;
            CapsuleVolumeOverlay.Visibility = Visibility.Collapsed;
            CapsulePrayerArrivalOverlay.Visibility = Visibility.Collapsed;
            CapsulePowerOverlay.Visibility = Visibility.Collapsed;
        }
        else if (_viewModel.IsPrayerArrivalVisible)
        {
            GamingCapsuleContent.Visibility = Visibility.Collapsed;
            PillNormalContent.Visibility = Visibility.Collapsed;
            CapsuleVolumeOverlay.Visibility = Visibility.Collapsed;
            CapsuleResolutionOverlay.Visibility = Visibility.Collapsed;
            CapsulePowerOverlay.Visibility = Visibility.Collapsed;
            CapsulePrayerArrivalOverlay.Visibility = Visibility.Visible;
        }
        else if (CapsulePowerOverlay.Visibility == Visibility.Visible)
        {
            // Charger / low-battery notice: yields to volume, the resolution toast and prayer arrival above.
            GamingCapsuleContent.Visibility = Visibility.Collapsed;
            PillNormalContent.Visibility = Visibility.Collapsed;
            CapsuleVolumeOverlay.Visibility = Visibility.Collapsed;
            CapsuleResolutionOverlay.Visibility = Visibility.Collapsed;
            CapsulePrayerArrivalOverlay.Visibility = Visibility.Collapsed;
        }
        else
        {
            CapsuleVolumeOverlay.Visibility = Visibility.Collapsed;
            CapsuleResolutionOverlay.Visibility = Visibility.Collapsed;
            CapsulePrayerArrivalOverlay.Visibility = Visibility.Collapsed;
            CapsulePowerOverlay.Visibility = Visibility.Collapsed;
            GamingCapsuleContent.Visibility = gaming ? Visibility.Visible : Visibility.Collapsed;
            PillNormalContent.Visibility = gaming ? Visibility.Collapsed : Visibility.Visible;
        }

        ApplyClockWeatherLayout();
        UpdateAgentsReadout();
        double targetWidth = GetCurrentCompactTargetWidth();
        double targetHeight = GetCurrentCompactTargetHeight();

        // Gaming readout: stay in the same layout between ticks, so follow the content immediately instead of restarting a 200 ms
        // animation (the content is centered, so a pill that lags behind it clips the Mochi on the left and the last value on the right).
        bool stayInGaming = gaming && _gamingPillShown && CompactPillBorder.ActualWidth > 0;
        bool enteringGaming = gaming && !_gamingPillShown;
        if (!gaming) CompactGamingReadout.Reset();
        _gamingPillShown = gaming;
        if (stayInGaming && DateTime.UtcNow < _gamingEntryEndsUtc)
        {
            // Still sliding into the gaming readout (pinning stats sends several changes at once): let the entry animation finish,
            // re-aimed at the latest size, instead of snapping to it.
            var remaining = _gamingEntryEndsUtc - DateTime.UtcNow;
            if (Math.Abs(CompactPillBorder.ActualWidth - targetWidth) > 0.5)
                CompactPillBorder.BeginAnimation(WidthProperty, new DoubleAnimation(targetWidth, remaining) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            if (Math.Abs(CompactPillBorder.ActualHeight - targetHeight) > 0.5)
                CompactPillBorder.BeginAnimation(HeightProperty, new DoubleAnimation(targetHeight, remaining) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            return;
        }
        if (stayInGaming)
        {
            if (Math.Abs(CompactPillBorder.ActualWidth - targetWidth) > 0.5)
            {
                CompactPillBorder.BeginAnimation(WidthProperty, null);
                CompactPillBorder.Width = targetWidth;
            }
            CompactPillBorder.BeginAnimation(HeightProperty, null);
            CompactPillBorder.Height = targetHeight;
            return;
        }

        double curWidth = CompactPillBorder.ActualWidth > 0 ? CompactPillBorder.ActualWidth : 44;
        double curHeight = CompactPillBorder.ActualHeight > 0 ? CompactPillBorder.ActualHeight : 36;
        bool widthChanged = Math.Abs(curWidth - targetWidth) >= 0.5;
        bool heightChanged = Math.Abs(curHeight - targetHeight) >= 0.5;
        if (!widthChanged && !heightChanged) return;

        if (!MochiDock.Controls.MotionTokens.AnimationsEnabled)
        {
            if (widthChanged)
            {
                CompactPillBorder.BeginAnimation(WidthProperty, null);
                CompactPillBorder.Width = targetWidth;
                if (!_isAdjustingVolume) CapsuleMarquee.UpdateMarquee(resetScroll: false);
            }
            if (heightChanged)
            {
                CompactPillBorder.BeginAnimation(HeightProperty, null);
                CompactPillBorder.Height = targetHeight;
            }
            return;
        }

        var duration = MochiDock.Controls.MotionTokens.EnterDuration;
        var ease = MochiDock.Controls.MotionTokens.EaseOut;
        if (enteringGaming) _gamingEntryEndsUtc = DateTime.UtcNow + duration;

        if (widthChanged)
        {
            var wAnim = new DoubleAnimation(curWidth, targetWidth, duration)
            {
                EasingFunction = ease
            };
            wAnim.Completed += (s, e) =>
            {
                if (!_isAdjustingVolume)
                {
                    CapsuleMarquee.UpdateMarquee(resetScroll: false);
                }
            };
            CompactPillBorder.BeginAnimation(WidthProperty, wAnim);
        }

        if (heightChanged)
        {
            var hAnim = new DoubleAnimation(curHeight, targetHeight, duration)
            {
                EasingFunction = ease
            };
            CompactPillBorder.BeginAnimation(HeightProperty, hAnim);
        }
    }

    private bool _prayerSizePending;
    private void UpdateCompactPillWidth()
    {
        if (!_viewModel.IsPrayerReminderVisible && !_viewModel.IsPrayerArrivalVisible) { UpdateCompactPillDimensions(); return; }
        if (_prayerSizePending) return;
        _prayerSizePending = true;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
        {
            _prayerSizePending = false;
            if (!_windowClosed) UpdateCompactPillDimensions();
        });
    }

    private bool UseCompactGamingReadout() => _viewModel.CompactCapsuleIconType == "Gaming" &&
        !_viewModel.IsPrayerReminderVisible && !_viewModel.IsPrayerArrivalVisible && !_viewModel.IsHardwareNoticeVisible && !_viewModel.IsNotificationInMainPill;

    private readonly MochiDock.Core.ExpansionTransition _expansionTransition = new();
    private bool _windowClosed;
    private void ApplyExpandState(bool expand)
    {
        if (_windowClosed || !_expansionTransition.Request(expand)) return;
        long generation = _expansionTransition.Generation;

        if (expand)
        {
            SyncWindowHeightForBanners();
            _volumeOverlayTimer.Stop();
            _isAdjustingVolume = false;
            CapsuleVolumeOverlay.Visibility = Visibility.Collapsed;
            CapsulePowerOverlay.Visibility = Visibility.Collapsed;
            PillNormalContent.Visibility = Visibility.Visible;
            var (w, h) = GetCardDimensions(_viewModel.ActiveCardType);
            CompactContainer.Visibility = Visibility.Collapsed;
            ExpandedBorder.Visibility = Visibility.Visible;

            if (!MochiDock.Controls.MotionTokens.AnimationsEnabled)
            {
                ExpandedBorder.BeginAnimation(WidthProperty, null);
                ExpandedBorder.BeginAnimation(HeightProperty, null);
                ExpandedBorder.Width = w;
                ExpandedBorder.Height = h;
                if (!_windowClosed && _expansionTransition.Complete(generation) && _expansionTransition.Desired != expand)
                    ApplyExpandState(_expansionTransition.Desired);
                return;
            }

            var duration = MochiDock.Controls.MotionTokens.ExpandDuration;
            var ease = MochiDock.Controls.MotionTokens.EaseOut;

            var wAnim = new DoubleAnimation(290, w, duration) { EasingFunction = ease };
            var hAnim = new DoubleAnimation(40, h, duration) { EasingFunction = ease };

            hAnim.Completed += (s, e) =>
            {
                if (_windowClosed || !_expansionTransition.Complete(generation)) return;
                if (_expansionTransition.Desired != expand) ApplyExpandState(_expansionTransition.Desired);
                else { var dimensions = GetCardDimensions(_viewModel.ActiveCardType); AnimateExpandedDimensions(dimensions.width, dimensions.height); }
            };

            ExpandedBorder.BeginAnimation(WidthProperty, wAnim);
            ExpandedBorder.BeginAnimation(HeightProperty, hAnim);
        }
        else
        {
            if (!MochiDock.Controls.MotionTokens.AnimationsEnabled)
            {
                ExpandedBorder.BeginAnimation(WidthProperty, null);
                ExpandedBorder.BeginAnimation(HeightProperty, null);
                if (!_windowClosed && _expansionTransition.Complete(generation))
                {
                    if (_expansionTransition.Desired) { ApplyExpandState(true); return; }
                    ExpandedBorder.Visibility = Visibility.Collapsed;
                    CompactContainer.Visibility = Visibility.Visible;
                    UpdateCompactPillWidth();
                }
                return;
            }

            var duration = MochiDock.Controls.MotionTokens.ExitDuration;
            var ease = MochiDock.Controls.MotionTokens.EaseExit;

            double returnWidth = GetCurrentCompactTargetWidth();
            var wAnim = new DoubleAnimation(ExpandedBorder.ActualWidth, returnWidth, duration) { EasingFunction = ease };
            var hAnim = new DoubleAnimation(ExpandedBorder.ActualHeight, 40, duration) { EasingFunction = ease };

            hAnim.Completed += (s, e) =>
            {
                if (_windowClosed || !_expansionTransition.Complete(generation)) return;
                if (_expansionTransition.Desired) { ApplyExpandState(true); return; }
                ExpandedBorder.Visibility = Visibility.Collapsed;
                CompactContainer.Visibility = Visibility.Visible;
                UpdateCompactPillWidth();
            };

            ExpandedBorder.BeginAnimation(WidthProperty, wAnim);
            ExpandedBorder.BeginAnimation(HeightProperty, hAnim);
        }
    }

    private void AnimateExpandedDimensions(double targetW, double targetH)
    {
        if (_windowClosed || _expansionTransition.Running) return;
        if (!MochiDock.Controls.MotionTokens.AnimationsEnabled)
        {
            ExpandedBorder.BeginAnimation(WidthProperty, null);
            ExpandedBorder.BeginAnimation(HeightProperty, null);
            ExpandedBorder.Width = targetW;
            ExpandedBorder.Height = targetH;
            return;
        }
        var duration = MochiDock.Controls.MotionTokens.ReflowDuration;
        var ease = MochiDock.Controls.MotionTokens.EaseOut;

        var wAnim = new DoubleAnimation(ExpandedBorder.ActualWidth, targetW, duration) { EasingFunction = ease };
        var hAnim = new DoubleAnimation(ExpandedBorder.ActualHeight, targetH, duration) { EasingFunction = ease };

        ExpandedBorder.BeginAnimation(WidthProperty, wAnim);
        ExpandedBorder.BeginAnimation(HeightProperty, hAnim);
    }
}
