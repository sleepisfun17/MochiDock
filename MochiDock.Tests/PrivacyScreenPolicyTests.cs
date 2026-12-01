using MochiDock.Core;
using Xunit;

namespace MochiDock.Tests;

public sealed class PrivacyScreenPolicyTests
{
    [Theory]
    [InlineData("1234", true)]
    [InlineData("00000000", true)]
    [InlineData("123", false)]
    [InlineData("123456789", false)]
    [InlineData("12a4", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsValidPin_ValidatesDigitLength4To8(string? pin, bool expected)
    {
        Assert.Equal(expected, PrivacyScreenPolicy.IsValidPin(pin));
    }

    [Fact]
    public void HashPin_AndVerifyPin_WorkWithUniqueSalts()
    {
        string h1 = PrivacyScreenPolicy.HashPin("2580");
        string h2 = PrivacyScreenPolicy.HashPin("2580");

        Assert.NotEqual(h1, h2);
        Assert.True(PrivacyScreenPolicy.VerifyPin("2580", h1));
        Assert.True(PrivacyScreenPolicy.VerifyPin("2580", h2));
        Assert.False(PrivacyScreenPolicy.VerifyPin("0000", h1));
        Assert.False(PrivacyScreenPolicy.VerifyPin("", h1));
        Assert.False(PrivacyScreenPolicy.VerifyPin("2580", null));
        Assert.False(PrivacyScreenPolicy.VerifyPin("2580", "malformed"));
    }

    [Fact]
    public void NextDriftOffset_StaysWithinBounds()
    {
        for (int i = 0; i < 40; i++)
        {
            var (x, y) = PrivacyScreenPolicy.NextDriftOffset(i, 90, 55);
            Assert.InRange(x, -90, 90);
            Assert.InRange(y, -55, 55);
        }
    }

    [Fact]
    public void SettingsTransfer_MarksPinHashLocalOnly()
    {
        Assert.Contains("PrivacyScreenPinHash", SettingsTransfer.LocalOnlyKeys);
    }
}
