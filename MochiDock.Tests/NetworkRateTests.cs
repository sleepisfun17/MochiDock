using System.Net.NetworkInformation;
using MochiDock.Core;
using Xunit;

namespace MochiDock.Tests;

public class NetworkRateTests
{
    static NetworkAdapterCandidate Nic(string id, string name, string desc, NetworkInterfaceType type, long speed, bool gateway, bool mac) =>
        new(id, name, desc, type, speed, gateway, mac);

    [Fact]
    public void PrimaryAdapterIgnoresVirtualAdapters()
    {
        var physical = Nic("eth", "Ethernet", "Intel I226-V", NetworkInterfaceType.Ethernet, 1_000_000_000, true, true);
        var tailscale = Nic("ts", "Tailscale", "Tailscale Tunnel", NetworkInterfaceType.Unknown, 100_000_000_000, false, false);
        var hyperv = Nic("hv", "vEthernet (Default Switch)", "Hyper-V Virtual Ethernet Adapter", NetworkInterfaceType.Ethernet, 10_000_000_000, false, true);
        Assert.Equal("eth", NetworkPolicy.SelectPrimaryId(new[] { tailscale, hyperv, physical }));
        // Feeding only the primary's counters counts the traffic once, however much the virtual adapters carry.
        var h = new NetworkHistory();
        h.Update(0, new[] { new AdapterCounter("eth", 0, 0) });
        h.Update(1, new[] { new AdapterCounter("eth", 70_000_000, 30_000_000) });
        Assert.Equal(70_000_000, h.Down);
    }

    [Fact]
    public void RateAboveLinkSpeedIsRejectedFromLiveValueAndPeak()
    {
        double? max = NetworkRateGuard.MaxBytesPerSecond(1_000_000_000);   // 137.5 MB/s
        Assert.Equal(137_500_000, max!.Value, 3);
        var h = new NetworkHistory();
        h.Update(0, new[] { new AdapterCounter("a", 0, 0) }, max);
        var ok = h.Update(1, new[] { new AdapterCounter("a", 50_000_000, 10_000_000) }, max);
        Assert.False(ok.Rejected);
        var bad = h.Update(2, new[] { new AdapterCounter("a", 400_000_000, 10_000_000) }, max);   // 350 MB/s down
        Assert.True(bad.Rejected);
        Assert.Equal(350_000_000, bad.DownRate);
        Assert.Equal(50_000_000, h.Down);                // the live value keeps the last good one
        Assert.Equal(50_000_000, h.PeakDown);
        Assert.Equal(50_000_000, h.Received);            // and the total does not take the bad sample
        var next = h.Update(3, new[] { new AdapterCounter("a", 420_000_000, 12_000_000) }, max);   // baseline moved on: 20 MB/s
        Assert.False(next.Rejected);
        Assert.Equal(20_000_000, h.Down);
    }

    [Fact]
    public void UnknownLinkSpeedSkipsTheGuard()
    {
        Assert.Null(NetworkRateGuard.MaxBytesPerSecond(0));
        Assert.Null(NetworkRateGuard.MaxBytesPerSecond(-1));
        Assert.False(NetworkRateGuard.Exceeds(1e12, 1e12, null));
        var h = new NetworkHistory();
        h.Update(0, new[] { new AdapterCounter("a", 0, 0) }, null);
        Assert.False(h.Update(1, new[] { new AdapterCounter("a", 5_000_000_000, 0) }, null).Rejected);
    }

    [Fact]
    public void SwitchingAdaptersDoesNotSpike()
    {
        double? max = NetworkRateGuard.MaxBytesPerSecond(1_000_000_000);
        var h = new NetworkHistory();
        h.Update(0, new[] { new AdapterCounter("eth", 1_000_000_000, 500_000_000) }, max);
        h.Update(1, new[] { new AdapterCounter("eth", 1_010_000_000, 500_100_000) }, max);
        var switched = h.Update(2, new[] { new AdapterCounter("wifi", 9_000_000_000, 8_000_000_000) }, max);
        Assert.False(switched.Rejected);
        Assert.Equal(0, h.Down);
        Assert.Equal(10_000_000, h.PeakDown);
        var after = h.Update(3, new[] { new AdapterCounter("wifi", 9_001_000_000, 8_000_000_000) }, max);
        Assert.Equal(1_000_000, after.DownRate);

        var taskbar = new ByteRateDelta();
        taskbar.Update(0, 100, 100);
        taskbar.Update(1, 200, 150);
        Assert.Equal(100, taskbar.LastReceivedDelta);
        taskbar.Reset();   // what the sampler does when the primary adapter changes
        Assert.Null(taskbar.Update(2, 9_000_000_000, 9_000_000_000));
    }

    [Fact]
    public void PeakMathIsUnchangedWithoutAGuard()
    {
        var h = new NetworkHistory();
        h.Update(0, new[] { new AdapterCounter("a", 0, 0) });
        h.Update(1, new[] { new AdapterCounter("a", 100, 10) });
        h.Update(2, new[] { new AdapterCounter("a", 150, 20) });
        Assert.Equal(100, h.PeakDown);
        Assert.Equal(50, h.Down);
        Assert.Equal(150, h.Received);
    }

    [Fact]
    public void ByteFormatUsesMbGbTb()
    {
        Assert.Equal("0 MB", NetworkUsageFormat.Bytes(0));
        Assert.Equal("512 MB", NetworkUsageFormat.Bytes(512L * 1024 * 1024));
        Assert.Equal("1.5 GB", NetworkUsageFormat.Bytes(1536L * 1024 * 1024));
        Assert.Equal("2.00 TB", NetworkUsageFormat.Bytes(2L * 1024 * 1024 * 1024 * 1024));
        Assert.Equal("999.9 GB", NetworkUsageFormat.Bytes((long)(999.9 * 1024 * 1024 * 1024)));
        Assert.Equal("0.98 TB", NetworkUsageFormat.Bytes(1000L * 1024 * 1024 * 1024));
        Assert.Equal("999.9 GB", NetworkUsageFormat.Bytes((long)(999.94 * 1024 * 1024 * 1024)));
        Assert.Equal("1.00 TB", NetworkUsageFormat.Bytes(1024L * 1024 * 1024 * 1024));
    }
}
