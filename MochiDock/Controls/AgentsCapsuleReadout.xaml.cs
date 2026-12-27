using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using MochiDock.Core;

namespace MochiDock.Controls;

/// <summary>The running AI agents inside the capsule: their logos, or the words "needs you".</summary>
public partial class AgentsCapsuleReadout : System.Windows.Controls.UserControl
{
    /// <summary>What can be pointed at on each side of the content.</summary>
    public const double HitPadding = 6;

    public AgentsCapsuleReadout()
    {
        InitializeComponent();
        ReadoutButton.Click += (_, _) => Clicked?.Invoke();
    }

    public event Action? Clicked;

    /// <summary>Shows the logos: of those that ask when the words are beside them (<paramref name="words"/>), else of all, with a dot when one asks. Returns the width of the content, without <see cref="HitPadding"/>.</summary>
    public double ShowLogos(AgentsBubbleState state, bool words)
    {
        Icons.ProviderIds = words ? state.WaitingProviderIds : state.ProviderIds;
        Icons.IsPulsing = state.Mode == AgentsBubbleMode.Working;
        AttentionDot.Visibility = !words && state.Mode == AgentsBubbleMode.NeedsInput ? Visibility.Visible : Visibility.Collapsed;
        return Measured(state);
    }

    /// <summary>Shows only the words "needs you", for the other side of the clock, and returns their width.</summary>
    public double ShowWords(AgentsBubbleState state)
    {
        Label.Text = AgentsBubble.CapsuleLabel(state);
        Label.Visibility = Visibility.Visible;
        return Measured(state);
    }

    private double Measured(AgentsBubbleState state)
    {
        System.Windows.Automation.AutomationProperties.SetName(ReadoutButton, "AI agents: " + state.Label);
        var content = (FrameworkElement)ReadoutButton.Content;
        content.InvalidateMeasure();   // a changed child alone does not reach its parent before the next layout pass
        content.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        return Math.Ceiling(content.DesiredSize.Width);
    }

    /// <summary>One short swell when an agent starts to need the user.</summary>
    public void Pop()
    {
        if (!MotionTokens.AnimationsEnabled) return;
        var swell = new DoubleAnimation(1, 1.12, MotionTokens.NudgeDuration) { AutoReverse = true, EasingFunction = MotionTokens.EaseOut, FillBehavior = FillBehavior.Stop };
        PopScale.BeginAnimation(ScaleTransform.ScaleXProperty, swell);
        PopScale.BeginAnimation(ScaleTransform.ScaleYProperty, swell);
    }
}
