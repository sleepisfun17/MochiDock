using MochiDock.Core;
using Xunit;

namespace MochiDock.Tests;

public sealed class AppVolumePolicyTests
{
    [Fact]
    public void BuildAppKey_PrefersSystemThenPackageFamilyThenProcessNameThenPid()
    {
        Assert.Equal(AppVolumePolicy.SystemSoundsKey, AppVolumePolicy.BuildAppKey(true, "Pkg_123", "svchost", 4));
        Assert.Equal("pkg:5319275a.whatsappdesktop_cv1g1gvanyjgm",
            AppVolumePolicy.BuildAppKey(false, "5319275A.WhatsAppDesktop_cv1g1gvanyjgm", "WhatsApp.Root", 9001));
        Assert.Equal("mailspring", AppVolumePolicy.BuildAppKey(false, null, "Mailspring.exe", 4200));
        Assert.Equal("pid:777", AppVolumePolicy.BuildAppKey(false, null, " ", 777));
    }

    [Theory]
    [InlineData("__system__", true)]
    [InlineData("pkg:5319275a.whatsappdesktop_cv1g1gvanyjgm", true)]
    [InlineData("whatsapp", true)]
    [InlineData("pid:1234", false)]
    [InlineData("PID:99", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void CanPin_RejectsEphemeralPidAndEmptyKeys(string? key, bool expected)
    {
        Assert.Equal(expected, AppVolumePolicy.CanPin(key));
    }

    [Fact]
    public void NormalizeLocks_DeduplicatesClampsAndDropsPidKeys()
    {
        var raw = new[]
        {
            new AppVolumeLock { AppKey = "pid:444", DisplayName = "Ghost", VolumePercent = 10 },
            new AppVolumeLock { AppKey = "WhatsApp.exe", DisplayName = "WhatsApp", VolumePercent = 150, IsMuted = false },
            new AppVolumeLock { AppKey = "whatsapp", DisplayName = "WhatsApp", VolumePercent = 20, IsMuted = true },
            new AppVolumeLock { AppKey = "pkg:5319275A.WhatsAppDesktop_cv1g1gvanyjgm", DisplayName = "WhatsApp", VolumePercent = -5 },
            new AppVolumeLock { AppKey = "pkg:", DisplayName = "Bad", VolumePercent = 50 },
        };

        var clean = AppVolumePolicy.NormalizeLocks(raw);
        Assert.Equal(2, clean.Count);
        Assert.Equal("whatsapp", clean[0].AppKey);
        Assert.Equal(20, clean[0].VolumePercent);
        Assert.True(clean[0].IsMuted);
        Assert.Equal("pkg:5319275a.whatsappdesktop_cv1g1gvanyjgm", clean[1].AppKey);
        Assert.Equal(0, clean[1].VolumePercent);
    }

    [Fact]
    public void NeedsEnforcement_DetectsVolumeOrMuteDrift()
    {
        var target = new AppVolumeLock { AppKey = "whatsapp", VolumePercent = 20, IsMuted = false };
        Assert.False(AppVolumePolicy.NeedsEnforcement(20, false, target));
        Assert.True(AppVolumePolicy.NeedsEnforcement(100, false, target));
        Assert.True(AppVolumePolicy.NeedsEnforcement(20, true, target));
    }

    [Fact]
    public void LoopGuard_SuppressesAfterBurstAndRecoversAfterCooldown()
    {
        var guard = new AppVolumeLoopGuard(maxBurst: 3, window: TimeSpan.FromSeconds(2), cooldown: TimeSpan.FromSeconds(10));
        var t0 = new DateTime(2026, 12, 30, 12, 0, 0, DateTimeKind.Utc);

        Assert.Equal(AppVolumeGuardDecision.Allow, guard.TryAcquire("whatsapp", t0));
        Assert.Equal(AppVolumeGuardDecision.Allow, guard.TryAcquire("whatsapp", t0.AddMilliseconds(200)));
        Assert.Equal(AppVolumeGuardDecision.Allow, guard.TryAcquire("whatsapp", t0.AddMilliseconds(400)));
        Assert.Equal(AppVolumeGuardDecision.JustSuppressed, guard.TryAcquire("whatsapp", t0.AddMilliseconds(600)));
        Assert.Equal(AppVolumeGuardDecision.Suppressed, guard.TryAcquire("whatsapp", t0.AddSeconds(5)));

        // Other apps stay unaffected
        Assert.Equal(AppVolumeGuardDecision.Allow, guard.TryAcquire("steam", t0.AddSeconds(5)));

        // Recovers after cooldown expires
        Assert.Equal(AppVolumeGuardDecision.Allow, guard.TryAcquire("whatsapp", t0.AddSeconds(12)));
    }

    [Fact]
    public void ComputeFlyoutPosition_AnchorsOverTrayAndClampsInsideWorkArea()
    {
        // Standard 1920x1040 work area (bottom taskbar), tray icon near right edge at x=1860, y=1060
        var (left, top) = AppVolumePolicy.ComputeFlyoutPosition(0, 0, 1920, 1040, 376, 480, anchorX: 1860, anchorY: 1060, margin: 10);
        Assert.Equal(1920 - 376 - 10, left); // clamped to right edge
        Assert.Equal(1040 - 480 - 10, top);  // anchored above bottom edge

        // Tray icon further left centers horizontally around anchor
        var (leftMid, _) = AppVolumePolicy.ComputeFlyoutPosition(0, 0, 1920, 1040, 376, 480, anchorX: 1200, anchorY: 1060, margin: 10);
        Assert.Equal(1200 - 188, leftMid);

        // Top taskbar: anchor near workTop -> opens below top edge
        var (_, topEdge) = AppVolumePolicy.ComputeFlyoutPosition(0, 40, 1920, 1080, 376, 480, anchorX: 1800, anchorY: 20, margin: 10);
        Assert.Equal(50, topEdge);

        // Hotkey (no anchor): parks bottom-right
        var (hkLeft, hkTop) = AppVolumePolicy.ComputeFlyoutPosition(0, 0, 1920, 1040, 376, 480, anchorX: null, anchorY: null, margin: 10);
        Assert.Equal(1920 - 376 - 10, hkLeft);
        Assert.Equal(1040 - 480 - 10, hkTop);
    }

    [Fact]
    public void SortSessionsWithPins_PlacesPinnedFirstThenUnpinnedWithSystemLast()
    {
        var input = new[]
        {
            new AppAudioSessionInfo("__system__", "System Sounds", 15, false, true),
            new AppAudioSessionInfo("zen", "Zen Browser", 50, false, false),
            new AppAudioSessionInfo("pkg:whatsapp", "WhatsApp", 20, false, false),
            new AppAudioSessionInfo("mailspring", "Mailspring", 20, false, false),
        };
        var pinned = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "pkg:whatsapp", "__system__" };

        var sorted = AudioMixer.SortSessions(input, pinned);
        Assert.Equal(new[] { "WhatsApp", "System Sounds", "Mailspring", "Zen Browser" }, sorted.Select(s => s.DisplayName));
    }

    [Theory]
    [InlineData(-1, 5)]
    [InlineData(0, 5)]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(3, 2)]
    [InlineData(4, 5)]
    [InlineData(5, 5)]
    [InlineData(8, 10)]
    [InlineData(10, 10)]
    [InlineData(50, 10)]
    public void NormalizeVolumeScrollStep_SnapsToPresetsWithFivePercentDefault(int input, int expected)
    {
        Assert.Equal(expected, AudioMixer.NormalizeVolumeScrollStep(input));
    }

    [Fact]
    public void FormatControlCenterTooltip_ShowsPercentOrMuted()
    {
        Assert.Contains("42%", AudioMixer.FormatControlCenterTooltip(42.2f, muted: false));
        Assert.Contains("Muted", AudioMixer.FormatControlCenterTooltip(42f, muted: true));
    }

    [Theory]
    [InlineData(1388, 760)]
    [InlineData(672, 656)]
    [InlineData(300, 284)]
    [InlineData(200, 240)]
    public void ClampFlyoutMaxHeight_StaysInsideWorkArea(double workHeight, double expected)
    {
        Assert.Equal(expected, AppVolumePolicy.ClampFlyoutMaxHeight(workHeight));
    }
}
