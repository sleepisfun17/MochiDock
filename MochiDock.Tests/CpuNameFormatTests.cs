using MochiDock.Core;
using Xunit;

namespace MochiDock.Tests;

public sealed class CpuNameFormatTests
{
    [Theory]
    [InlineData("13th Gen Intel(R) Core(TM) i9-13900KF", "Intel Core i9-13900KF")]
    [InlineData("Intel(R) Core(TM) i7-10700K CPU @ 3.80GHz", "Intel Core i7-10700K")]
    [InlineData("AMD Ryzen 9 7950X 16-Core Processor", "AMD Ryzen 9 7950X")]
    [InlineData("AMD Ryzen 7 7840U w/ Radeon 780M Graphics", "AMD Ryzen 7 7840U")]
    [InlineData("AMD Ryzen 5 5600G with Radeon Graphics", "AMD Ryzen 5 5600G")]
    [InlineData("CPU", "CPU")]
    [InlineData("", "CPU")]
    [InlineData(null, "CPU")]
    public void Shorten_StripsBoilerplateAndFallsBackCleanly(string? input, string expected)
    {
        Assert.Equal(expected, CpuNameFormat.Shorten(input));
    }
}
