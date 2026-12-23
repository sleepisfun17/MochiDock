using MochiDock.Core;

namespace MochiDock.Tests;

public class LowDiskTests
{
    private const long Gb = 1024L * 1024 * 1024;
    private static readonly DateTime Today = new(2026, 12, 22);

    [Fact]
    public void SmallDrivesUseATenthOfTheirSize()
    {
        Assert.True(LowDisk.IsLow(new("C:", 9 * Gb, 500 * Gb), 10));
        Assert.False(LowDisk.IsLow(new("C:", 10 * Gb, 500 * Gb), 10));
        Assert.False(LowDisk.IsLow(new("R:", Gb / 2, Gb), 10));
        Assert.True(LowDisk.IsLow(new("R:", Gb / 20, Gb), 10));
        Assert.False(LowDisk.IsLow(new("X:", 0, 0), 10));
        Assert.Equal((LowDisk.DefaultLimitGb, 50), (LowDisk.ValidLimit(7), LowDisk.ValidLimit(50)));
    }

    [Fact]
    public void EachDriveIsToldOnceADay()
    {
        DriveSpace c = new("C:", (long)(8.24 * Gb), 500 * Gb), d = new("D:", 640L * 1024 * 1024, 1000 * Gb), e = new("E:", 300 * Gb, 1000 * Gb);
        var told = new Dictionary<string, string> { ["C:"] = "2026-12-22", ["D:"] = "2026-12-21" };
        Assert.Equal([d], LowDisk.Due([c, d, e], 10, told, Today));
        Assert.Equal([c, d], LowDisk.Due([c, d, e], 10, told, Today.AddDays(1)));
        Assert.Equal("Drive C: is almost full · 8.2 GB free", LowDisk.Text([c]));
        Assert.Equal("2 drives are almost full · C: 8.2 GB, D: 640 MB free", LowDisk.Text([c, d]));
    }
}
