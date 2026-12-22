using MochiDock.Core;

namespace MochiDock.Tests;

public class ClipboardPickerOrderTests
{
    private static string Order(int pinned, int copies) =>
        string.Join(" ", ClipboardPolicy.PickerOrder([.. Enumerable.Repeat(true, pinned), .. Enumerable.Repeat(false, copies)]));

    [Theory]
    [InlineData(0, 3, "0 1 2")]
    [InlineData(2, 3, "2 3 4 0 1")]
    [InlineData(2, 9, "2 3 4 5 6 7 8 0 1 9 10")]           // seven copies and both pinned items have a number
    [InlineData(6, 7, "6 7 8 9 10 0 1 2 3 4 5 11 12")]     // many pinned items leave the five newest copies in front
    [InlineData(3, 0, "0 1 2")]
    [InlineData(0, 0, "")]
    public void NewestCopiesThenPinnedThenTheRest(int pinned, int copies, string expected) => Assert.Equal(expected, Order(pinned, copies));
}
