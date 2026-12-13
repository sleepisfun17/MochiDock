using MochiDock.Core;

namespace MochiDock.Tests;

public class AmdCustomResolutionTests
{
    [Fact]
    public void EncodeEntry_2304x1440_AllHz_MatchesBigEndianBcd()
    {
        var entry = new AmdCustomResolutionEntry(2304, 1440, 0);
        byte[] bytes = AmdCustomResolutionCodec.EncodeEntry(entry);

        Assert.Equal(new byte[] { 0x23, 0x04, 0x14, 0x40, 0x00, 0x00, 0x00, 0x00 }, bytes);
    }

    [Fact]
    public void EncodeEntry_WithExplicitRefreshRate_EncodesRefreshBcd()
    {
        var entry = new AmdCustomResolutionEntry(1920, 1440, 280);
        byte[] bytes = AmdCustomResolutionCodec.EncodeEntry(entry);

        Assert.Equal(new byte[] { 0x19, 0x20, 0x14, 0x40, 0x02, 0x80, 0x00, 0x00 }, bytes);
    }

    [Fact]
    public void EncodeAll_DecodeAll_RoundTripsAndDeduplicates()
    {
        var input = new[]
        {
            new AmdCustomResolutionEntry(2304, 1440, 0),
            new AmdCustomResolutionEntry(2304, 1440, 0), // duplicate
            new AmdCustomResolutionEntry(1920, 1440, 0),
            new AmdCustomResolutionEntry(1728, 1080, 280),
        };

        byte[] encoded = AmdCustomResolutionCodec.EncodeAll(input);
        Assert.Equal(24, encoded.Length);

        var decoded = AmdCustomResolutionCodec.DecodeAll(encoded);
        Assert.Equal(3, decoded.Count);
        Assert.Equal(new AmdCustomResolutionEntry(2304, 1440, 0), decoded[0]);
        Assert.Equal(new AmdCustomResolutionEntry(1920, 1440, 0), decoded[1]);
        Assert.Equal(new AmdCustomResolutionEntry(1728, 1080, 280), decoded[2]);
    }

    [Fact]
    public void DecodeAll_SkipsInvalidNibblesZeroEntriesAndTrailingBytes()
    {
        byte[] raw =
        {
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, // all zeros
            0x2A, 0x00, 0x14, 0x40, 0x00, 0x00, 0x00, 0x00, // invalid nibble A
            0x23, 0x04, 0x14, 0x40, 0x00, 0x00, 0x00, 0x00, // valid 2304x1440
            0x19, 0x20                                      // incomplete trailing chunk
        };

        var decoded = AmdCustomResolutionCodec.DecodeAll(raw);
        Assert.Single(decoded);
        Assert.Equal(new AmdCustomResolutionEntry(2304, 1440, 0), decoded[0]);
    }

    [Theory]
    [InlineData(640, 480, 0, true)]
    [InlineData(7680, 4320, 280, true)]
    [InlineData(2304, 1440, 0, true)]
    [InlineData(639, 480, 0, false)]
    [InlineData(640, 479, 0, false)]
    [InlineData(7681, 4320, 0, false)]
    [InlineData(2304, 1440, 15, false)]
    [InlineData(2304, 1440, 1001, false)]
    public void IsValid_EnforcesBounds(int width, int height, int refresh, bool expected)
    {
        bool actual = AmdCustomResolutionCodec.IsValid(width, height, refresh, out _);
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("Advanced Micro Devices, Inc.", "Some GPU", true)]
    [InlineData("AMD", "AMD Radeon RX 9070 XT", true)]
    [InlineData("NVIDIA", "NVIDIA GeForce RTX 4090", false)]
    [InlineData(null, null, false)]
    public void IsAmdDisplayAdapter_MatchesExpectedStrings(string? provider, string? desc, bool expected)
    {
        Assert.Equal(expected, AmdCustomResolutionCodec.IsAmdDisplayAdapter(provider, desc));
    }
}
