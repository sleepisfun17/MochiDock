using MochiDock.Core;
using Xunit;

namespace MochiDock.Tests;

public class WhatsAppReplyGracePolicyTests
{
    [Theory]
    [InlineData("628123456@s.whatsapp.net", "628123456")]
    [InlineData("120363149869384300@g.us", "120363149869384300")]
    [InlineData("142262386323602@lid", "142262386323602")]
    [InlineData("  628123456@c.us  ", "628123456")]
    [InlineData(null, "")]
    public void NormalizeChatKey_StripsDomainSuffixes(string? input, string expected)
    {
        Assert.Equal(expected, WhatsAppReplyGracePolicy.NormalizeChatKey(input));
    }

    [Fact]
    public void ShouldSuppressOutgoingEcho_MatchesSameAccountAndChat()
    {
        Assert.True(WhatsAppReplyGracePolicy.ShouldSuppressOutgoingEcho(
            "628123@s.whatsapp.net", "dev-1", "628123@s.whatsapp.net", "dev-1"));

        Assert.True(WhatsAppReplyGracePolicy.ShouldSuppressOutgoingEcho(
            "628123@s.whatsapp.net", "dev-1", "628123@c.us", "dev-1"));

        Assert.False(WhatsAppReplyGracePolicy.ShouldSuppressOutgoingEcho(
            "628123@s.whatsapp.net", "dev-1", "628123@s.whatsapp.net", "dev-2"));

        Assert.False(WhatsAppReplyGracePolicy.ShouldSuppressOutgoingEcho(
            "628123@s.whatsapp.net", "dev-1", "628999@s.whatsapp.net", "dev-1"));

        Assert.False(WhatsAppReplyGracePolicy.ShouldSuppressOutgoingEcho(
            null, "dev-1", "628123@s.whatsapp.net", "dev-1"));

        // A reply to one chat must not swallow another chat's read event whose id contains it.
        Assert.False(WhatsAppReplyGracePolicy.ShouldSuppressOutgoingEcho(
            "628123@s.whatsapp.net", "dev-1", "6281234567@s.whatsapp.net", "dev-1"));
        Assert.True(WhatsAppReplyGracePolicy.ShouldSuppressOutgoingEcho(
            "628123@s.whatsapp.net", "dev-1", "628123:7@s.whatsapp.net", "dev-1"));
    }

    [Fact]
    public void ShouldAutoDismissNow_RequiresGraceDeadlineAndIdleUser()
    {
        var now = DateTimeOffset.UtcNow;
        var past = now.AddSeconds(-1);
        var future = now.AddSeconds(5);

        Assert.True(WhatsAppReplyGracePolicy.ShouldAutoDismissNow(true, now, past, false, false, false));
        Assert.False(WhatsAppReplyGracePolicy.ShouldAutoDismissNow(false, now, past, false, false, false));
        Assert.False(WhatsAppReplyGracePolicy.ShouldAutoDismissNow(true, now, future, false, false, false));
        Assert.False(WhatsAppReplyGracePolicy.ShouldAutoDismissNow(true, now, past, true, false, false));
        Assert.False(WhatsAppReplyGracePolicy.ShouldAutoDismissNow(true, now, past, false, true, false));
        Assert.False(WhatsAppReplyGracePolicy.ShouldAutoDismissNow(true, now, past, false, false, true));
    }

    [Theory]
    [InlineData(true, false, true, false)]
    [InlineData(true, true, false, true)]
    [InlineData(false, false, false, false)]
    [InlineData(false, true, false, false)]
    public void EnterAndShiftEnter_DistinguishSendVsNewline(
        bool isEnter, bool isShift, bool expectedSend, bool expectedNewline)
    {
        Assert.Equal(expectedSend, WhatsAppReplyGracePolicy.ShouldSendOnEnter(isEnter, isShift));
        Assert.Equal(expectedNewline, WhatsAppReplyGracePolicy.ShouldInsertNewline(isEnter, isShift));
    }

    [Theory]
    [InlineData(false, false, false, false)]
    [InlineData(false, true, true, false)]
    [InlineData(true, false, false, false)]
    [InlineData(true, true, false, true)]
    [InlineData(true, false, true, true)]
    public void ShouldPreserveActiveReplyTarget_PreservesWhenTypingOrFocused(
        bool hasCurrent, bool hasDraft, bool isFocused, bool expected)
    {
        Assert.Equal(expected, WhatsAppReplyGracePolicy.ShouldPreserveActiveReplyTarget(hasCurrent, hasDraft, isFocused));
    }
}
