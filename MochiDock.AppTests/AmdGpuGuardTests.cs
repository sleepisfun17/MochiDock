using MochiDock.Services;

namespace MochiDock.AppTests;

public sealed class AmdGpuGuardTests
{
    /// <summary>Fails after a LibreHardwareMonitor update that changes its internals: AMD sensors would then be left out.</summary>
    [Fact]
    public void MatchesTheLibrary() => Assert.True(AmdGpuGuard.Fits);
}
