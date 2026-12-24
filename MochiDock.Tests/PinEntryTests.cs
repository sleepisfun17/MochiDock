using MochiDock.Core;
using Xunit;

namespace MochiDock.Tests;

public sealed class PinEntryTests
{
    [Fact]
    public void OnlyTheSamePinTwiceIsConfirmed()
    {
        var entry = new PinEntry();
        Assert.Equal(PinEntryStep.Invalid, entry.Next("12"));
        Assert.False(entry.Confirming);
        Assert.Equal(PinEntryStep.TypeAgain, entry.Next("1234"));
        Assert.Equal(PinEntryStep.Different, entry.Next("12334"));
        Assert.Equal(PinEntryStep.TypeAgain, entry.Next("1234"));   // starts over
        Assert.Equal(PinEntryStep.Confirmed, entry.Next("1234"));
        Assert.False(entry.Confirming);
        entry.Next("1234");
        entry.Reset();
        Assert.Equal(PinEntryStep.TypeAgain, entry.Next("1234"));
    }
}
