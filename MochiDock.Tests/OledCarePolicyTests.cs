using System;
using System.Collections.Generic;
using System.Linq;
using MochiDock.Core;
using Xunit;

namespace MochiDock.Tests;

public class OledCarePolicyTests
{
    [Fact]
    public void StepZeroIsHome()
    {
        Assert.Equal((0, 0), OledCarePolicy.ShiftForStep(0, allowVertical: true));
        Assert.Equal((0, 0), OledCarePolicy.ShiftForStep(0, allowVertical: false));
    }

    [Fact]
    public void ShiftsStayWithinWholePixelLimitsAndVisitManyPositions()
    {
        var seen = new HashSet<(int, int)>();
        for (int step = -40; step < 200; step++)
        {
            var (x, y) = OledCarePolicy.ShiftForStep(step, allowVertical: true);
            Assert.InRange(x, -OledCarePolicy.MaxShiftX, OledCarePolicy.MaxShiftX);
            Assert.InRange(y, -OledCarePolicy.MaxShiftY, OledCarePolicy.MaxShiftY);
            seen.Add((x, y));
        }
        Assert.True(seen.Count >= 10, $"only {seen.Count} distinct positions");
    }

    [Fact]
    public void LoopIsCentredSoWearIsSpreadEvenly()
    {
        var loop = Enumerable.Range(0, 15).Select(s => OledCarePolicy.ShiftForStep(s, allowVertical: true)).ToList();
        Assert.InRange(loop.Average(p => p.X), -0.5, 0.5);
        Assert.InRange(loop.Average(p => p.Y), -0.5, 0.5);
    }

    [Fact]
    public void NotchNeverMovesVertically()
    {
        for (int step = 0; step < 60; step++)
            Assert.Equal(0, OledCarePolicy.ShiftForStep(step, allowVertical: false).Y);
    }

    [Theory]
    [InlineData(true, 5, 6, false, false, true)]
    [InlineData(true, 5, 4, false, false, false)]   // not idle long enough
    [InlineData(false, 5, 60, false, false, false)] // feature off
    [InlineData(true, 0, 60, false, false, false)]  // "Never"
    [InlineData(true, 5, 60, true, false, false)]   // pointer on the dock or expanded
    [InlineData(true, 5, 60, false, true, false)]   // a notice is showing
    [InlineData(true, 5, 5, false, false, true)]    // exactly at the threshold
    public void DimRules(bool enabled, int dimAfter, int idleMinutes, bool inUse, bool notice, bool expected) =>
        Assert.Equal(expected, OledCarePolicy.ShouldDim(enabled, dimAfter, TimeSpan.FromMinutes(idleMinutes), inUse, notice));

    [Fact]
    public void UnknownIdleTimeNeverDims() =>
        Assert.False(OledCarePolicy.ShouldDim(true, 2, TimeSpan.Zero, false, false));

    [Theory]
    [InlineData(0, 0)]
    [InlineData(10, 10)]
    [InlineData(7, OledCarePolicy.DefaultDimAfterMinutes)]
    [InlineData(-3, OledCarePolicy.DefaultDimAfterMinutes)]
    public void DimDelaySnapsToTheOfferedChoices(int saved, int expected) =>
        Assert.Equal(expected, OledCarePolicy.NormalizeDimAfterMinutes(saved));

    [Fact]
    public void SettingsDefaultOffAndOldFilesLoad()
    {
        var fresh = new MochiDock.Models.AppSettings();
        Assert.False(fresh.OledCareEnabled);
        Assert.Equal(OledCarePolicy.DefaultDimAfterMinutes, fresh.OledDimAfterMinutes);
        var old = System.Text.Json.JsonSerializer.Deserialize<MochiDock.Models.AppSettings>("{\"HideInFullscreen\": true}");
        Assert.False(old!.OledCareEnabled);
        var odd = System.Text.Json.JsonSerializer.Deserialize<MochiDock.Models.AppSettings>("{\"OledCareEnabled\": true, \"OledDimAfterMinutes\": 99}");
        odd!.Normalize();
        Assert.True(odd.OledCareEnabled);
        Assert.Equal(OledCarePolicy.DefaultDimAfterMinutes, odd.OledDimAfterMinutes);
    }

    [Theory]
    [InlineData(false, 5, 60, false, false)] // feature off
    [InlineData(true, 0, 60, false, false)]  // "Never"
    [InlineData(true, 5, 4, false, false)]   // not idle long enough
    [InlineData(true, 5, 60, true, false)]   // pointer on a strip
    [InlineData(true, 5, 0, false, false)]   // unknown idle time
    [InlineData(true, 5, 5, false, true)]    // exactly at the threshold
    public void TaskbarDimRules(bool enabled, int dimAfter, int idleMinutes, bool pointerOnStrip, bool expected) =>
        Assert.Equal(expected, OledCarePolicy.ShouldDimTaskbar(enabled, dimAfter, TimeSpan.FromMinutes(idleMinutes), pointerOnStrip));

    [Theory]
    [InlineData(3, 2, 3, 5, 5, 3, 2)]    // inside the room
    [InlineData(-3, -2, 3, 5, 5, -3, -2)]
    [InlineData(3, 0, 0, 5, 5, 0, 0)]    // no margin reserved: no sideways move
    [InlineData(3, 2, 3, 0, 0, 3, 0)]    // no free rows: no vertical move
    [InlineData(1, -2, 3, 1, 3, 1, -1)]  // asymmetric room clamps each direction on its own
    [InlineData(1, 2, 3, 1, 3, 1, 2)]
    public void TaskbarShiftIsClampedToTheRoomAroundTheContent(int x, int y, int margin, int top, int bottom, int expectedX, int expectedY) =>
        Assert.Equal((expectedX, expectedY), OledCarePolicy.ClampTaskbarShift(x, y, margin, top, bottom));

    [Fact]
    public void EveryOrbitStepStaysInsideTheReservedMargin()
    {
        for (int step = 0; step < 60; step++)
        {
            var (x, y) = OledCarePolicy.ShiftForStep(step, allowVertical: true);
            var (cx, cy) = OledCarePolicy.ClampTaskbarShift(x, y, OledCarePolicy.MaxShiftX, 2, 2);
            Assert.Equal((x, y), (cx, cy));
        }
    }

    [Theory]
    [InlineData(true, false, 56, 110)]
    [InlineData(true, true, 96, 200)]
    [InlineData(false, false, 36, 95)]
    [InlineData(false, true, 64, 180)]
    public void PillAlphasKeepTheEstablishedLookWhenNotDimmed(bool dark, bool strong, int fill, int border) =>
        Assert.Equal(((byte)fill, (byte)border), OledCarePolicy.TaskbarPillAlpha(dark, strong, dimmed: false));

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public void DimmedPillIsCalmAndBorderless(bool dark, bool strong)
    {
        var (fill, border) = OledCarePolicy.TaskbarPillAlpha(dark, strong, dimmed: true);
        Assert.Equal(0, border);
        Assert.Equal(OledCarePolicy.TaskbarPillAlpha(dark, strong: false, dimmed: false).Fill, fill);
    }

    [Fact]
    public void TaskbarFrameReservesTheMarginOnlyWhenEnabled()
    {
        Assert.Equal(0, TaskbarOledFrame.Off.MarginX);
        Assert.Equal(OledCarePolicy.MaxShiftX, new TaskbarOledFrame(true, 0, 0, false).MarginX);
        Assert.Equal(new TaskbarOledFrame(true, 1, 2, true), new TaskbarOledFrame(true, 1, 2, true));
        Assert.NotEqual(new TaskbarOledFrame(true, 1, 2, false), new TaskbarOledFrame(true, 1, 2, true));
    }
}
