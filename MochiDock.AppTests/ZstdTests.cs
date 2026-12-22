using System.IO;
using System.Text;
using MochiDock.Services;

namespace MochiDock.AppTests;

/// <summary>The zstd library reads what web servers send, so a package update cannot silently stop the Claude Desktop usage reader.</summary>
public sealed class ZstdTests
{
    private static readonly byte[] Text = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("{\"five_hour\":{\"utilization\":42}}", 2000)));

    [Fact]
    public void AWholeFrameIsRead()
    {
        using var compressor = new ZstdSharp.Compressor(3);
        Assert.Equal(Text, AiUsageService.DecompressZstd(compressor.Wrap(Text).ToArray()));
    }

    // A streamed response does not say its size up front.
    [Fact]
    public void AStreamedFrameIsRead()
    {
        using var output = new MemoryStream();
        using (var stream = new ZstdSharp.CompressionStream(output, 3, leaveOpen: true))
            foreach (var part in Text.Chunk(5000)) { stream.Write(part); stream.Flush(); }
        Assert.Equal(Text, AiUsageService.DecompressZstd(output.ToArray()));
    }

    [Fact]
    public void DamagedDataGivesNothing()
    {
        using var compressor = new ZstdSharp.Compressor(3);
        var data = compressor.Wrap(Text).ToArray();
        Assert.Null(AiUsageService.DecompressZstd(data[..(data.Length / 2)]));
        Assert.Null(AiUsageService.DecompressZstd(new byte[] { 0x28, 0xb5, 0x2f, 0xfd, 1, 2, 3 }));
    }
}
