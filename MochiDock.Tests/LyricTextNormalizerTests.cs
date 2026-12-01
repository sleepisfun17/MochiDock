using MochiDock.Core;
using Xunit;

namespace MochiDock.Tests;

public class LyricTextNormalizerTests
{
    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("Ｉ　Ｌｏｖｅ　Ｙｏｕ　１２３", "I Love You 123")]
    [InlineData("君とＳＯＳ！", "君とSOS!")]
    [InlineData("（ｒｅｍｉｘ）　ｖｅｒ．２", "(remix) ver．2")]
    [InlineData("「ありがとう、またね。」", "「ありがとう、またね。」")]
    [InlineData("アイウエオ　かきくけこ", "アイウエオ かきくけこ")]
    public void NormalizeDisplayLine_ConvertsFullwidthLatinDigitsAndSpaces(string? input, string expected)
    {
        Assert.Equal(expected, LyricTextNormalizer.NormalizeDisplayLine(input));
    }
}
