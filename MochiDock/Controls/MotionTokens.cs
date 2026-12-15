using System.Windows;
using System.Windows.Media.Animation;

namespace MochiDock.Controls;

/// <summary>
/// Shared motion tokens and reduced-motion gate for WPF animations.
/// Character motion exceptions (documented, not UI controls):
/// - <see cref="MascotControl"/>: <c>ElasticEase</c> on <c>WobbleDizzy</c> and <c>PetMochi</c>.
/// - <see cref="MascotStatusBadge"/>: 560 ms attention pop on <c>Alert</c>/<c>Excited</c>.
/// - <see cref="MarqueeTextBlock"/>: continuous horizontal scroll for clipped overflow text.
/// </summary>
public static class MotionTokens
{
    public const int EnterMs = 200;
    public const int ExitMs = 140;
    public const int ExitFastMs = 120;
    public const int ExpandMs = 220;
    public const int PopoverInMs = 160;
    public const int PopoverOutMs = 110;
    public const int TabMs = 156;
    public const int NudgeMs = 140;
    public const int GamingShiftMs = 250;
    public const int VolumeScrubMs = 100;
    public const int ReflowMs = 180;

    public static bool AnimationsEnabled => SystemParameters.ClientAreaAnimation;

    public static TimeSpan EnterDuration => TimeSpan.FromMilliseconds(EnterMs);
    public static TimeSpan ExitDuration => TimeSpan.FromMilliseconds(ExitMs);
    public static TimeSpan ExitFastDuration => TimeSpan.FromMilliseconds(ExitFastMs);
    public static TimeSpan ExpandDuration => TimeSpan.FromMilliseconds(ExpandMs);
    public static TimeSpan PopoverInDuration => TimeSpan.FromMilliseconds(PopoverInMs);
    public static TimeSpan PopoverOutDuration => TimeSpan.FromMilliseconds(PopoverOutMs);
    public static TimeSpan TabDuration => TimeSpan.FromMilliseconds(TabMs);
    public static TimeSpan NudgeDuration => TimeSpan.FromMilliseconds(NudgeMs);
    public static TimeSpan GamingShiftDuration => TimeSpan.FromMilliseconds(GamingShiftMs);
    public static TimeSpan VolumeScrubDuration => TimeSpan.FromMilliseconds(VolumeScrubMs);
    public static TimeSpan ReflowDuration => TimeSpan.FromMilliseconds(ReflowMs);

    public static IEasingFunction EaseOut { get; } = CreateFrozen(new CubicEase { EasingMode = EasingMode.EaseOut });
    public static IEasingFunction EaseExit { get; } = CreateFrozen(new CubicEase { EasingMode = EasingMode.EaseIn });

    private static IEasingFunction CreateFrozen(Freezable ease)
    {
        if (ease.CanFreeze) ease.Freeze();
        return (IEasingFunction)ease;
    }
}
