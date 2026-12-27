using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using MochiDock.Controls;
using MochiDock.Core;

namespace MochiDock;

/// <summary>
/// The Agents Bubble beside the capsule and the session list under it. The list is part of this window, not a Popup, so it follows the
/// interface size, the top-most order and "Hide from screen capture" like the dock itself.
/// </summary>
public partial class MainWindow
{
    private const double AgentsBubbleGap = 8, CompanionBubbleSpace = 46, AgentsWindowEdge = 12;

    private readonly DispatcherTimer _agentsOpenTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly DispatcherTimer _agentsCloseTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private AgentsBubbleState _agentsShown = AgentsBubbleState.Idle;
    private double _agentsWidth;
    private bool _agentsPopoverOpen;

    private void SetUpAgentsBubble()
    {
        _agentsOpenTimer.Tick += (_, _) => { _agentsOpenTimer.Stop(); if (AgentsPill.IsMouseOver) OpenAgentsPopover(); };
        _agentsCloseTimer.Tick += (_, _) => { _agentsCloseTimer.Stop(); if (!AgentsPill.IsMouseOver && !AgentsPopover.IsMouseOver) CloseAgentsPopover(); };
        AgentsPill.Clicked += OpenAgentsPopover;
        AgentsPopoverList.SessionOpened += CloseAgentsPopover;
        AgentsPopoverContent.SizeChanged += (_, _) => PlaceAgentsPopover();
        AgentsBubbleHost.SizeChanged += (_, _) => QueuePlaceAgentsPopover();
        CompactPillBorder.SizeChanged += (_, _) => QueuePlaceAgentsPopover();
        Deactivated += (_, _) => { if (!AgentsPill.IsMouseOver && !AgentsPopover.IsMouseOver) CloseAgentsPopover(); };
        Closed += (_, _) => { _agentsOpenTimer.Stop(); _agentsCloseTimer.Stop(); };
    }

    private void UpdateAgentsBubble()
    {
        if (_windowClosed) return;
        if (!_viewModel.IsAgentsBubbleVisible)
        {
            _agentsShown = AgentsBubbleState.Idle;
            CloseAgentsPopover();
            AnimateAgentsBubble(0);
            return;
        }
        var state = _viewModel.AgentsBubbleState;
        // Beside a wide capsule (a long notice, lyrics) only the logos fit in the window.
        double room = BaseWindowWidth - AgentsWindowEdge * 2 - GetCurrentCompactTargetWidth() - AgentsBubbleGap - (_viewModel.HasCompanionBubble ? CompanionBubbleSpace : 0);
        bool pop = AgentsBubble.ShouldPop(_agentsShown, state);
        AnimateAgentsBubble(AgentsBubbleGap + AgentsPill.Show(state, room));
        _agentsShown = state;
        if (pop) AgentsPill.Pop();
    }

    private void AnimateAgentsBubble(double width)
    {
        if (Math.Abs(width - _agentsWidth) < 0.5) return;
        _agentsWidth = width;
        if (width > 0) AgentsBubbleHost.Visibility = Visibility.Visible;
        if (!MotionTokens.AnimationsEnabled || !CompactContainer.IsVisible)
        {
            AgentsBubbleHost.BeginAnimation(WidthProperty, null);
            AgentsBubbleHost.BeginAnimation(OpacityProperty, null);
            AgentsBubbleHost.Width = width;
            if (width <= 0) AgentsBubbleHost.Visibility = Visibility.Collapsed;
            return;
        }
        var duration = width > 0 ? MotionTokens.EnterDuration : MotionTokens.ExitDuration;
        var ease = width > 0 ? MotionTokens.EaseOut : MotionTokens.EaseExit;
        var grow = new DoubleAnimation(AgentsBubbleHost.Width, width, duration) { EasingFunction = ease };
        grow.Completed += (_, _) => { if (!_windowClosed && _agentsWidth <= 0) AgentsBubbleHost.Visibility = Visibility.Collapsed; };
        double opacity = AgentsBubbleHost.Width <= 0 ? 0 : AgentsBubbleHost.Opacity;
        AgentsBubbleHost.BeginAnimation(WidthProperty, grow);
        AgentsBubbleHost.BeginAnimation(OpacityProperty, new DoubleAnimation(opacity, width > 0 ? 1 : 0, duration) { EasingFunction = ease });
    }

    private void AgentsBubble_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _agentsCloseTimer.Stop();
        if (!_agentsPopoverOpen) _agentsOpenTimer.Start();
    }

    private void AgentsBubble_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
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

    /// <summary>Under the bubble and inside the window, with the tail at the middle of the bubble.</summary>
    private void PlaceAgentsPopover()
    {
        if (!_agentsPopoverOpen || !AgentsPill.IsVisible) return;
        double width = AgentsPopover.Width, height = AgentsPopoverContent.ActualHeight;
        if (height <= 0) return;
        var middle = AgentsPill.TranslatePoint(new System.Windows.Point(AgentsPill.ActualWidth / 2, AgentsPill.ActualHeight), ScaleRoot);
        double left = Math.Clamp(middle.X - width / 2, AgentsWindowEdge, Math.Max(AgentsWindowEdge, ScaleRoot.ActualWidth - width - AgentsWindowEdge));
        AgentsPopover.Margin = new Thickness(left, middle.Y + 2, 0, 0);
        AgentsPopoverShape.Data = SpeechBubbleGeometry.Build(width, height, SpeechBubbleGeometry.DefaultRadius, middle.X - left, tailOnTop: true);
    }
}
