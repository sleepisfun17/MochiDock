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

    [Theory]
    [InlineData(0, false)]
    [InlineData(14.9, false)]
    [InlineData(15, true)]
    [InlineData(30, true)]
    public void ShouldAutoHidePinPrompt_HidesAfterIdleTimeout(double seconds, bool expected)
    {
        Assert.Equal(expected, PrivacyScreenPolicy.ShouldAutoHidePinPrompt(TimeSpan.FromSeconds(seconds)));
    }

    [Fact]
    public void SettingsTransfer_MarksPinHashLocalOnly()
    {
        Assert.Contains("PrivacyScreenPinHash", SettingsTransfer.LocalOnlyKeys);
    }

    [Fact]
    public void ParseSize_AndMetricsFor_ScaleMonotonically()
    {
        Assert.Equal(PrivacyScreenSize.Small, PrivacyScreenPolicy.ParseSize("small"));
        Assert.Equal(PrivacyScreenSize.Large, PrivacyScreenPolicy.ParseSize("LARGE"));
        Assert.Equal(PrivacyScreenSize.Medium, PrivacyScreenPolicy.ParseSize("invalid"));

        var sm = PrivacyScreenPolicy.MetricsFor(PrivacyScreenSize.Small);
        var md = PrivacyScreenPolicy.MetricsFor(PrivacyScreenSize.Medium);
        var lg = PrivacyScreenPolicy.MetricsFor(PrivacyScreenSize.Large);
        Assert.True(sm.ClockFontSize < md.ClockFontSize && md.ClockFontSize < lg.ClockFontSize);
        Assert.True(sm.CardWidth < md.CardWidth && md.CardWidth < lg.CardWidth);
    }

    [Fact]
    public void ParseNotificationDetail_HandlesAliasesAndDefaultsToCountsOnly()
    {
        Assert.Equal(PrivacyScreenNotificationDetail.CountsOnly, PrivacyScreenPolicy.ParseNotificationDetail(null));
        Assert.Equal(PrivacyScreenNotificationDetail.CountsOnly, PrivacyScreenPolicy.ParseNotificationDetail("CountsOnly"));
        Assert.Equal(PrivacyScreenNotificationDetail.SenderAndTitle, PrivacyScreenPolicy.ParseNotificationDetail("Sender"));
        Assert.Equal(PrivacyScreenNotificationDetail.FullPreview, PrivacyScreenPolicy.ParseNotificationDetail("FullPreview"));
    }

    [Fact]
    public void BuildNotifications_CountsOnly_ReturnsBadgesWithoutCards()
    {
        var t = new DateTime(2026, 12, 7, 14, 0, 0);
        var items = new[]
        {
            new PrivacyNotificationInput("Email", "Email", "Boss — Q4", "Please review", t, "#4DA3FF"),
            new PrivacyNotificationInput("WhatsApp", "WhatsApp", "Alice", "Hey!", t.AddMinutes(1), "#25D366"),
            new PrivacyNotificationInput("WhatsApp", "WhatsApp", "Bob", "Lunch?", t.AddMinutes(2), "#25D366"),
        };

        var proj = PrivacyScreenPolicy.BuildNotifications(items, PrivacyScreenNotificationDetail.CountsOnly);
        Assert.True(proj.HasAny);
        Assert.Equal(2, proj.Badges.Count);
        Assert.Equal("WhatsApp · 2", proj.Badges[0].DisplayText);
        Assert.Equal("Email · 1", proj.Badges[1].DisplayText);
        Assert.Empty(proj.Cards);
        Assert.Equal(0, proj.OverflowCount);
    }

    [Fact]
    public void BuildNotifications_SenderAndTitle_StripsPreviewAndOrdersNewestFirst()
    {
        var t = new DateTime(2026, 12, 7, 14, 0, 0);
        var items = new[]
        {
            new PrivacyNotificationInput("Email", "Email", "Old", "Secret body", t, "#4DA3FF"),
            new PrivacyNotificationInput("Discord", "Discord", "New", "Secret msg", t.AddMinutes(5), "#7289DA"),
        };

        var proj = PrivacyScreenPolicy.BuildNotifications(items, PrivacyScreenNotificationDetail.SenderAndTitle);
        Assert.Equal(2, proj.Cards.Count);
        Assert.Equal("New", proj.Cards[0].SenderOrTitle);
        Assert.False(proj.Cards[0].HasPreview);
        Assert.Equal("", proj.Cards[0].Preview);
        Assert.Equal("14:05", proj.Cards[0].TimeText);
    }

    [Fact]
    public void BuildNotifications_FullPreview_TruncatesAndCountsOverflow()
    {
        var t = new DateTime(2026, 12, 7, 14, 0, 0);
        string longBody = "Line1\r\nLine2\t\t" + new string('a', 120);
        var items = new[]
        {
            new PrivacyNotificationInput("WhatsApp", "WhatsApp", "A", longBody, t.AddMinutes(5), "#25D366"),
            new PrivacyNotificationInput("WhatsApp", "WhatsApp", "B", "2", t.AddMinutes(4), "#25D366"),
            new PrivacyNotificationInput("WhatsApp", "WhatsApp", "C", "3", t.AddMinutes(3), "#25D366"),
            new PrivacyNotificationInput("WhatsApp", "WhatsApp", "D", "4", t.AddMinutes(2), "#25D366"),
            new PrivacyNotificationInput("WhatsApp", "WhatsApp", "E", "5", t.AddMinutes(1), "#25D366"),
        };

        var proj = PrivacyScreenPolicy.BuildNotifications(items, PrivacyScreenNotificationDetail.FullPreview, maxCards: 4);
        Assert.Equal(4, proj.Cards.Count);
        Assert.Equal(1, proj.OverflowCount);
        Assert.Equal("+1 more", proj.OverflowText);
        Assert.True(proj.Cards[0].HasPreview);
        Assert.EndsWith("…", proj.Cards[0].Preview);
        Assert.DoesNotContain("\r", proj.Cards[0].Preview);
        Assert.DoesNotContain("\n", proj.Cards[0].Preview);
    }
}
