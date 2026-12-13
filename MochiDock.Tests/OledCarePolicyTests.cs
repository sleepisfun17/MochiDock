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
}
