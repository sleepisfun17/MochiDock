using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using MochiDock.Controls;
using MochiDock.Core;

namespace MochiDock;

/// <summary>
/// The running AI agents inside the capsule and the session list under them. The list is part of this window, not a Popup, so it follows the
/// interface size, the top-most order and "Hide from screen capture" like the dock itself.
/// </summary>
public partial class MainWindow
{
    private const double AgentsWindowEdge = 12;

    private readonly DispatcherTimer _agentsOpenTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly DispatcherTimer _agentsCloseTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private AgentsBubbleState _agentsShown = AgentsBubbleState.Idle;
    private bool _agentsReadoutShown;
    private double _agentsExtra;                 // what the logos add to the capsule, also while it still shrinks after they left
    private double _agentsWidthWithout;          // the capsule without them
    // When the text stays centered (beside Mochi, or in the place of the music bars): the side columns without and with them.
    private (double Left, double Right, double LeftWith, double RightWith)? _agentsColumns;
    private bool _agentsInBarsPlace;
    private bool _agentsPopoverOpen;

    private bool IsPointerOnAgents => AgentsReadout.IsMouseOver || AgentsWords.IsMouseOver;

    private void SetUpAgentsBubble()
    {
        _agentsOpenTimer.Tick += (_, _) => { _agentsOpenTimer.Stop(); if (IsPointerOnAgents) OpenAgentsPopover(); };
        _agentsCloseTimer.Tick += (_, _) => { _agentsCloseTimer.Stop(); if (!IsPointerOnAgents && !AgentsPopover.IsMouseOver) CloseAgentsPopover(); };
        AgentsReadout.Clicked += OpenAgentsPopover;
        AgentsWords.Clicked += OpenAgentsPopover;
        AgentsReadout.IsVisibleChanged += (_, _) => { if (!AgentsReadout.IsVisible) CloseAgentsPopover(); };
        AgentsReadout.SizeChanged += (_, _) => QueuePlaceAgentsPopover();
        AgentsPopoverList.SessionOpened += CloseAgentsPopover;
        AgentsPopoverContent.SizeChanged += (_, _) => PlaceAgentsPopover();
        CompactPillBorder.SizeChanged += (_, _) => { ApplyAgentsReserve(); QueuePlaceAgentsPopover(); };
        Deactivated += (_, _) => { if (!IsPointerOnAgents && !AgentsPopover.IsMouseOver) CloseAgentsPopover(); };
        Closed += (_, _) => { _agentsOpenTimer.Stop(); _agentsCloseTimer.Stop(); };
    }

    /// <summary>The logos share the capsule with everything but a game's readout and the notices that take all of it.</summary>
    private bool HasAgentsSlot() => _viewModel.IsAgentsBubbleVisible && !_isAdjustingVolume && !UseCompactGamingReadout() && !_viewModel.IsPrayerArrivalVisible &&
        CapsuleResolutionOverlay.Visibility != Visibility.Visible && CapsulePowerOverlay.Visibility != Visibility.Visible;

    /// <summary>
    /// Where the logos go. <paramref name="Clock"/>: the resting capsule when they sit beside Mochi, across from a badge or the <paramref name="Words"/>-wide words ("needs you", "Thinking").
    /// <paramref name="Sides"/>: the columns while a song plays (<paramref name="Bars"/>: in the place of the music bars) or the focus timer runs (beside Mochi).
    /// </summary>
    private readonly record struct AgentsPlace(double Extra, double RightMargin = 0, CapsuleClockLayoutResult? Clock = null, double Words = 0, CapsuleAgentsSides? Sides = null, bool Bars = false);

    private AgentsPlace MeasureAgentsSlot()
    {
        if (!HasAgentsSlot()) return default;
        var state = _viewModel.AgentsBubbleState;
        // Words only beside the resting clock; next to a song, a timer or a message a dot does.
        string text = _viewModel.AgentCapsuleWords;
        bool words = text.Length > 0 && _viewModel.IsRestingClockPill;
        double logos = AgentsReadout.ShowLogos(state, words);
        double wordsWidth = words ? AgentsWords.ShowWords(state, text) : 0;

        // The rotation position ("1/3") needs the right side for itself.
        if (_viewModel.IsAudioWaveformVisible && !_viewModel.ShowRotationPosition)
        {
            var sides = CapsuleAgentsSlot.InBarsPlace(logos);
            return new(sides.Extra, (sides.Right - logos) / 2, Sides: sides, Bars: true);
        }
        if (_viewModel.IsPomodoroInMainPill)
        {
            var sides = CapsuleAgentsSlot.BesideFocusTimer(_viewModel.ShowMascot ? PillMascotHost.Width : 0, logos,
                _viewModel.IsWeatherInMainPill ? FocusWeatherSideColumn : CapsuleAgentsSlot.SideColumn,
                Math.Max(MeasureCapsuleText(FocusTimerSample), MeasureCapsuleText(_viewModel.CompactCapsuleText)), TickerChrome, CompactWidthWithoutAgents());
            return new(sides.Extra, Sides: sides);
        }

        double clock, right;
        if (MeasureClockWeatherLayout() is { } badge) (clock, right) = (badge.ClockColumn - CapsuleClockLayout.ClockSafety, CapsuleAgentsSlot.RightWidth(badge));
        else if (words) (clock, right) = (MeasureCapsuleText(_viewModel.CompactCapsuleText), wordsWidth + RightIconsBesideWords());
        else
        {
            var rim = CapsuleAgentsSlot.AtRim(logos, FreeSpaceAtRim());
            return new(rim.Extra, rim.RightMargin);
        }
        var layout = CapsuleAgentsSlot.BesideMochi(clock, _viewModel.ShowMascot ? PillMascotHost.Width : 0, logos, right,
            CapsuleClockLayout.Parse(_viewModel.Settings.CapsuleClockLayout), CompactPillBorder.BorderThickness.Left + CompactPillBorder.BorderThickness.Right);
        return new(Math.Max(0, layout.PillWidth - CompactWidthWithoutAgents()), Clock: layout, Words: wordsWidth);
    }

    /// <summary>The muted microphone or the update arrow, when they share the right side with the words.</summary>
    private double RightIconsBesideWords()
    {
        if (PillWeatherBadge.Parent is not FrameworkElement icons) return 0;
        icons.InvalidateMeasure();
        icons.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        double width = icons.DesiredSize.Width - icons.Margin.Left - icons.Margin.Right;
        return width > 0 ? width + CapsuleAgentsSlot.Gap : 0;
    }

    /// <summary>The empty space at the capsule's right rim: beside the resting clock its column (see PillCol2), else only the usual margin.</summary>
    private double FreeSpaceAtRim() =>
        !_viewModel.IsRestingClockPill || _viewModel.IsMicMutedIconVisible || _viewModel.Updates.IsNudgeVisible ? CapsuleAgentsSlot.Edge
        : _viewModel.ShowMascot ? 48 : NoMascotLeftEdge;

    /// <summary>After <see cref="ApplyClockWeatherLayout"/>: places the logos, and hands their space over as the capsule grows or shrinks.</summary>
    private void UpdateAgentsReadout()
    {
        if (_windowClosed) return;
        var state = _viewModel.AgentsBubbleState;
        bool shown = HasAgentsSlot();
        bool wasCentered = _agentsColumns is not null, inBarsPlace = false;
        _agentsWidthWithout = CompactWidthWithoutAgents();
        _agentsColumns = null;
        if (shown)
        {
            var place = MeasureAgentsSlot();
            _agentsExtra = place.Extra;
            PlaceAgentsReadout(place);
            inBarsPlace = place.Bars;
        }
        // A centered text stays centered all the time, so nothing is held back for logos that leave.
        else if (PillNormalContent.Visibility != Visibility.Visible || wasCentered) _agentsExtra = 0;
        ApplyAgentsReserve();
        GiveBarsPlaceToAgents(inBarsPlace);
        FadeAgentsReadout(shown);

        bool asks = _viewModel.IsAgentsBubbleVisible && state.Mode == AgentsBubbleMode.NeedsInput;
        CompactPillBorder.SetResourceReference(System.Windows.Controls.Border.BorderBrushProperty, asks ? "IslandWarningBrush" : "IslandBorderBrush");
        if (shown && AgentsBubble.ShouldPop(_agentsShown, state)) AgentsReadout.Pop();
        _agentsShown = _viewModel.IsAgentsBubbleVisible ? state : AgentsBubbleState.Idle;
    }

    /// <summary>The logos replace the music bars; the bars fade in again while the logos fade out.</summary>
    private void GiveBarsPlaceToAgents(bool give)
    {
        if (give == _agentsInBarsPlace) return;
        _agentsInBarsPlace = give;
        PillRightAnchors.BeginAnimation(OpacityProperty, null);
        if (give)
        {
            PillRightAnchors.Visibility = Visibility.Hidden;   // hidden, so the bars do not animate either
            return;
        }
        PillRightAnchors.ClearValue(VisibilityProperty);   // back to its style
        if (MotionTokens.AnimationsEnabled && CompactContainer.IsVisible)
            PillRightAnchors.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, MotionTokens.EnterDuration) { EasingFunction = MotionTokens.EaseOut, FillBehavior = FillBehavior.Stop });
    }

    private void PlaceAgentsReadout(AgentsPlace place)
    {
        bool besideMochi = place.Clock is not null || (place.Sides is not null && !place.Bars);
        var side = besideMochi ? System.Windows.HorizontalAlignment.Left : System.Windows.HorizontalAlignment.Right;
        if (AgentsReadout.HorizontalAlignment != side)
        {
            AgentsReadout.HorizontalAlignment = side;
            _agentsReadoutShown = false;   // fades in at the other side
            AgentsReadout.BeginAnimation(OpacityProperty, null);
            AgentsReadout.Opacity = 0;
        }
        AgentsWords.Visibility = place.Words > 0 ? Visibility.Visible : Visibility.Collapsed;
        double besideMochiLeft = CapsuleAgentsSlot.Edge + (_viewModel.ShowMascot ? PillMascotHost.Width + CapsuleAgentsSlot.Gap : 0) - AgentsCapsuleReadout.HitPadding;
        if (place.Sides is { } sides)
        {
            _agentsColumns = (PillCol0.Width.Value, PillCol2.Width.Value, sides.Left, sides.Right);
            if (!place.Bars)
            {
                KeepRightAnchorsInPlace();
                PillMascotHost.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
                PillMascotHost.Margin = new Thickness(CapsuleAgentsSlot.Edge, 0, 0, 0);
                AgentsReadout.Margin = new Thickness(besideMochiLeft, 0, 0, 0);
                return;
            }
        }
        if (place.Clock is not { } layout)
        {
            AgentsReadout.Margin = new Thickness(0, 0, Math.Max(0, place.RightMargin - AgentsCapsuleReadout.HitPadding), 0);
            return;
        }

        bool badge = place.Words <= 0;
        double restingColumn = _viewModel.ShowMascot ? 48 : PillCol0.Width.Value;   // the resting clock's columns in the XAML, or without Mochi its edge
        _agentsColumns = badge ? (PillCol0.Width.Value, PillCol2.Width.Value, layout.LeftColumn, layout.RightColumn)
            : (restingColumn, restingColumn, layout.LeftColumn, layout.RightColumn);
        CapsuleClockWeatherArranger.Apply(layout, PillCol0, PillCol2, PillMascotHost, PillRightAnchors, PillWeatherBadge, PillTickerContent);
        AgentsReadout.Margin = new Thickness(besideMochiLeft, 0, 0, 0);
        if (badge) return;
        AgentsWords.Margin = new Thickness(0, 0, layout.Edge - AgentsCapsuleReadout.HitPadding, 0);
        var icons = PillRightAnchors.Margin;
        PillRightAnchors.Margin = new Thickness(0, 0, icons.Right + place.Words + CapsuleAgentsSlot.Gap, 0);
    }

    /// <summary>The tomato (and the weather) keep their distance from the rim when their column gets wider.</summary>
    private void KeepRightAnchorsInPlace()
    {
        PillRightAnchors.InvalidateMeasure();
        PillRightAnchors.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        double rim = Math.Max(0, (PillCol2.Width.Value - PillRightAnchors.DesiredSize.Width) / 2);
        PillRightAnchors.HorizontalAlignment = System.Windows.HorizontalAlignment.Right;
        PillRightAnchors.Margin = new Thickness(0, 0, rim, 0);
    }

    private void ApplyAgentsReserve()
    {
        double width = CompactPillBorder.ActualWidth;
        double reserve = width > 0 ? CapsuleAgentsSlot.Reserve(_agentsExtra, width, _agentsWidthWithout) : _agentsExtra;
        if (!_agentsReadoutShown && reserve < 1 && !HasAgentsSlot()) _agentsExtra = reserve = 0;
        if (_agentsColumns is { } c)
        {
            double part = _agentsExtra > 0 ? reserve / _agentsExtra : 1;
            PillCol0.Width = new GridLength(c.Left + (c.LeftWith - c.Left) * part);
            PillCol2.Width = new GridLength(c.Right + (c.RightWith - c.Right) * part);
            reserve = 0;
        }
        if (PillNormalContent.Margin.Right != reserve) PillNormalContent.Margin = new Thickness(0, 0, reserve, 0);
    }

    private void FadeAgentsReadout(bool show)
    {
        if (show == _agentsReadoutShown) return;
        _agentsReadoutShown = show;
        if (!show) AgentsWords.Visibility = Visibility.Collapsed;   // the badge returns to its place
        if (show) AgentsReadout.Visibility = Visibility.Visible;
        if (!MotionTokens.AnimationsEnabled || !CompactContainer.IsVisible)
        {
            AgentsReadout.BeginAnimation(OpacityProperty, null);
            AgentsReadout.Opacity = show ? 1 : 0;
            if (!show) AgentsReadout.Visibility = Visibility.Collapsed;
            return;
        }
        var fade = new DoubleAnimation(show ? 1 : 0, show ? MotionTokens.EnterDuration : MotionTokens.ExitDuration) { EasingFunction = show ? MotionTokens.EaseOut : MotionTokens.EaseExit };
        fade.Completed += (_, _) => { if (!_windowClosed && !_agentsReadoutShown) AgentsReadout.Visibility = Visibility.Collapsed; };
        AgentsReadout.BeginAnimation(OpacityProperty, fade);
    }

    // Pointing at the logos opens the list of sessions, not the card.
    private void AgentsReadout_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _hoverExpandTimer.Stop();
        _agentsCloseTimer.Stop();
        if (!_agentsPopoverOpen) _agentsOpenTimer.Start();
    }

    private void AgentsReadout_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        AgentsPopover_MouseLeave(sender, e);
        if (CompactPillBorder.IsMouseOver) IslandBorder_MouseEnter(CompactPillBorder, e);   // on to the rest of the capsule
    }

    private void AgentsPopover_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e) => _agentsCloseTimer.Stop();

    private void AgentsPopover_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _agentsOpenTimer.Stop();
        if (_agentsPopoverOpen) { _agentsCloseTimer.Stop(); _agentsCloseTimer.Start(); }
    }

    private void OpenAgentsPopover()
    {
        _agentsOpenTimer.Stop();
        if (_agentsPopoverOpen || _windowClosed || _policyHidden || _viewModel.IsExpanded || !_viewModel.IsAgentsBubbleVisible) return;
        _agentsPopoverOpen = true;
        AgentsPopover.Visibility = Visibility.Visible;
        AgentsPopover.UpdateLayout();
        PlaceAgentsPopover();
        AgentsPopover.BeginAnimation(OpacityProperty, MotionTokens.AnimationsEnabled
            ? new DoubleAnimation(0, 1, MotionTokens.PopoverInDuration) { EasingFunction = MotionTokens.EaseOut }
            : null);
    }

    private void CloseAgentsPopover()
    {
        _agentsOpenTimer.Stop();
        _agentsCloseTimer.Stop();
        if (!_agentsPopoverOpen) return;
        _agentsPopoverOpen = false;
        if (!MotionTokens.AnimationsEnabled || !IsVisible)
        {
            AgentsPopover.BeginAnimation(OpacityProperty, null);
            AgentsPopover.Visibility = Visibility.Collapsed;
            return;
        }
        var fade = new DoubleAnimation(0, MotionTokens.PopoverOutDuration) { EasingFunction = MotionTokens.EaseExit };
        fade.Completed += (_, _) => { if (!_agentsPopoverOpen) AgentsPopover.Visibility = Visibility.Collapsed; };
        AgentsPopover.BeginAnimation(OpacityProperty, fade);
    }

    private void QueuePlaceAgentsPopover()
    {
        if (_agentsPopoverOpen) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, PlaceAgentsPopover);
    }

    /// <summary>Under the logos and inside the window, with the tail at their middle.</summary>
    private void PlaceAgentsPopover()
    {
        if (!_agentsPopoverOpen || !AgentsReadout.IsVisible) return;
        double width = AgentsPopover.Width, height = AgentsPopoverContent.ActualHeight;
        if (height <= 0) return;
        var middle = AgentsReadout.TranslatePoint(new System.Windows.Point(AgentsReadout.ActualWidth / 2, AgentsReadout.ActualHeight), ScaleRoot);
        double left = Math.Clamp(middle.X - width / 2, AgentsWindowEdge, Math.Max(AgentsWindowEdge, ScaleRoot.ActualWidth - width - AgentsWindowEdge));
        AgentsPopover.Margin = new Thickness(left, middle.Y + 2, 0, 0);
        AgentsPopoverShape.Data = SpeechBubbleGeometry.Build(width, height, SpeechBubbleGeometry.DefaultRadius, middle.X - left, tailOnTop: true);
    }
}
