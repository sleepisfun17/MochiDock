using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using MochiDock.Core;

namespace MochiDock.Controls;

/// <summary>The Agents Bubble: the pill beside the capsule that says which AI agents work and who needs the user.</summary>
public partial class AgentsBubblePill : System.Windows.Controls.UserControl
{
    private const double SidePadding = 12, Gap = 7, DotSize = 6, Border = 1.2;

    public AgentsBubblePill()
    {
        InitializeComponent();
        PillButton.Click += (_, _) => Clicked?.Invoke();
    }

    public event Action? Clicked;

    public AgentsBubbleState State { get; private set; } = AgentsBubbleState.Idle;

    /// <summary>Shows <paramref name="state"/>, as icons only when <paramref name="room"/> is too small for the text, and returns the width that needs.</summary>
    public double Show(AgentsBubbleState state, double room)
    {
        State = state;
        bool attention = state.Tone == NoticeTone.Attention;
        double icons = AgentIconStack.WidthOf(state.ProviderIds.Count) + (SidePadding + Border) * 2 + (attention ? Gap + DotSize : 0);
        double full = icons + Gap + MeasureLabel(state.Label);
        bool showLabel = full <= room;

        Icons.ProviderIds = state.ProviderIds;
        Icons.IsPulsing = state.Mode == AgentsBubbleMode.Working;
        AttentionDot.Visibility = attention ? Visibility.Visible : Visibility.Collapsed;
        Label.Text = state.Label;
        Label.Visibility = showLabel ? Visibility.Visible : Visibility.Collapsed;
        PillButton.Tag = attention ? "Attention" : null;
        System.Windows.Automation.AutomationProperties.SetName(PillButton, "AI agents: " + state.Label);
        return Math.Ceiling(showLabel ? full : icons);
    }

    /// <summary>One short swell when an agent starts to need the user.</summary>
    public void Pop()
    {
        if (!MotionTokens.AnimationsEnabled) return;
        var swell = new DoubleAnimation(1, 1.08, MotionTokens.NudgeDuration) { AutoReverse = true, EasingFunction = MotionTokens.EaseOut, FillBehavior = FillBehavior.Stop };
        PopScale.BeginAnimation(ScaleTransform.ScaleXProperty, swell);
        PopScale.BeginAnimation(ScaleTransform.ScaleYProperty, swell);
    }

    private double MeasureLabel(string text)
    {
        var formatted = new FormattedText(text, CultureInfo.CurrentUICulture, Label.FlowDirection,
            new Typeface(Label.FontFamily, Label.FontStyle, Label.FontWeight, Label.FontStretch), Label.FontSize,
            System.Windows.Media.Brushes.Black, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        return Math.Ceiling(formatted.WidthIncludingTrailingWhitespace) + 3;   // tabular digits can be a little wider than measured
    }
}
