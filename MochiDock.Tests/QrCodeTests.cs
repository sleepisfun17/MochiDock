using System.Security.Cryptography;
using System.Text;
using MochiDock.Core;

namespace MochiDock.Tests;

public class QrCodeTests
{
    private static string Rows(QrCode code) =>
        string.Join('\n', Enumerable.Range(0, code.Size).Select(y => string.Concat(Enumerable.Range(0, code.Size).Select(x => code[x, y] ? '#' : '.'))));

    private static string Text(int length) => string.Concat(Enumerable.Range(0, length).Select(i => (char)('!' + i * 7 % 90)));

    [Theory]
    [InlineData(1, 1)]
    [InlineData(14, 1)]
    [InlineData(15, 2)]
    [InlineData(62, 4)]
    [InlineData(180, 9)]
    [InlineData(181, 10)]
    [InlineData(213, 10)]
    public void TheSmallestVersionThatFitsIsUsed(int length, int version)
    {
        var code = QrCode.Create(Text(length))!;
        Assert.Equal((version, 17 + 4 * version), (code.Version, code.Size));
    }

    [Fact]
    public void NothingOrTooMuchHasNoCode()
    {
        Assert.Null(QrCode.Create(null));
        Assert.Null(QrCode.Create(""));
        Assert.Null(QrCode.Create(Text(214)));
    }

    // Codes that a separate QR reader read back correctly when this was written; a change here means phones may no longer read them.
    [Theory]
    [InlineData("http://192.168.1.20:51234/#0123456789abcdef", "4B10DDC8B139EEAA")]
    [InlineData("Größe ✓", "B8951DA46BE880D2")]
    public void KnownCodesStayTheSame(string text, string hash) =>
        Assert.Equal(hash, Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(Rows(QrCode.Create(text)!))))[..16]);
}
