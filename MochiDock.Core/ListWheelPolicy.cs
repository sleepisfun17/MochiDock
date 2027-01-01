namespace MochiDock.Core;

/// <summary>
/// Decides what a wheel notch does in a scrolling list that holds sliders. Over a slider it changes the slider, elsewhere it
/// scrolls. A scroll that started on the list stays a scroll while sliders pass under a resting pointer, until the wheel pauses
/// or the pointer moves, so scrolling through the list never changes a level by accident.
/// </summary>
public sealed class ListWheelPolicy
{
    public const int PauseMs = 400;
    /// <summary>Pointer travel between two notches that counts as moving on purpose, not as shake from turning the wheel.</summary>
    public const double MoveTolerance = 12;

    private bool _scrolling;
    private long _lastMs;
    private double _lastX, _lastY;

    /// <summary>True when this notch should change the slider, false when it should scroll the list.</summary>
    /// <param name="overSlider">The pointer is on a slider.</param>
    /// <param name="canScroll">The list is longer than its view.</param>
    /// <param name="forceSlider">Shift is held.</param>
    public bool ChangesSlider(bool overSlider, bool canScroll, bool forceSlider, double x, double y, long nowMs)
    {
        bool sameScroll = _scrolling && nowMs - _lastMs < PauseMs
            && Math.Abs(x - _lastX) <= MoveTolerance && Math.Abs(y - _lastY) <= MoveTolerance;
        bool change = overSlider && (!canScroll || forceSlider || !sameScroll);
        _scrolling = !change;
        (_lastMs, _lastX, _lastY) = (nowMs, x, y);
        return change;
    }
}
