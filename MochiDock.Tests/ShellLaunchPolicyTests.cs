using MochiDock.Core;

namespace MochiDock.Tests;

public class ShellLaunchPolicyTests
{
    [Theory]
    [InlineData("https://quran.com", "https://quran.com/")]
    [InlineData("  https://example.com/a b?q=\"x\"  ", "https://example.com/a%20b?q=%22x%22")]
    [InlineData("http://localhost:3000/", "http://localhost:3000/")]
    [InlineData("mailto:someone@example.com", "mailto:someone@example.com")]
    [InlineData("discord://", "discord:///")]
    [InlineData("mailspring://", "mailspring:///")]
    public void WebMailAndKnownAppLinksAreAllowedAndEscaped(string text, string expected)
    {
        Assert.True(ShellLaunchPolicy.TryNormalizeUri(text, out var uri));
        Assert.Equal(expected, uri.Value);
    }

    [Fact]
    public void TheWhatsAppProtocolIsAllowed()
    {
        Assert.True(ShellLaunchPolicy.TryNormalizeUri("whatsapp:", out var uri));
        Assert.StartsWith("whatsapp:", uri.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("quran.com")]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    [InlineData(@"C:\Windows\System32\calc.exe")]
    [InlineData(@"\\server\share\run.exe")]
    [InlineData("javascript:alert(1)")]
    [InlineData("ms-settings:privacy")]
    [InlineData("search-ms:query=x")]
    [InlineData("https://")]
    [InlineData("https://example.com/\nnext")]
    public void FilesScriptsAndUnknownSchemesAreRefused(string? text) =>
        Assert.False(ShellLaunchPolicy.TryNormalizeUri(text, out _));

    [Fact]
    public void ALinkIsPassedToExplorerAsOneQuotedArgument()
    {
        Assert.True(ShellLaunchPolicy.TryNormalizeUri("https://quran.com/", out var uri));
        Assert.Equal("\"https://quran.com/\"", ShellLaunchPolicy.UriArguments(uri));
    }

    [Theory]
    [InlineData(@"C:\Users\me\Downloads", "\"C:\\Users\\me\\Downloads\"")]
    [InlineData(@"C:\Users\me\Downloads\", "\"C:\\Users\\me\\Downloads\"")]
    [InlineData(@"C:\", "\"C:\\.\"")]
    [InlineData(@"C:\Users\me\..\me\Downloads", "\"C:\\Users\\me\\Downloads\"")]
    public void FoldersAreQuotedWithoutATrailingBackslash(string path, string expected) =>
        Assert.Equal(expected, ShellLaunchPolicy.OpenFolderArguments(path));

    [Fact]
    public void ASelectedFileUsesTheSelectSwitch() =>
        Assert.Equal("/select,\"C:\\Users\\me\\a b.txt\"", ShellLaunchPolicy.SelectFileArguments(@"C:\Users\me\a b.txt"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(@"relative\folder")]
    [InlineData(@"\rooted\but\no\drive")]
    [InlineData("C:\\a\" /select,\"C:\\b")]
    [InlineData("/select,C:\\x")]
    public void UnusablePathsGiveNoArguments(string? path)
    {
        Assert.Null(ShellLaunchPolicy.OpenFolderArguments(path));
        Assert.Null(ShellLaunchPolicy.SelectFileArguments(path));
    }

    [Theory]
    [InlineData("com.squirrel.Discord.Discord", "\"shell:AppsFolder\\com.squirrel.Discord.Discord\"")]
    [InlineData("5319275A.WhatsAppDesktop_cv1g1gvanyjgm!App", "\"shell:AppsFolder\\5319275A.WhatsAppDesktop_cv1g1gvanyjgm!App\"")]
    public void StartMenuAppsOpenThroughTheAppsFolder(string id, string expected) =>
        Assert.Equal(expected, ShellLaunchPolicy.AppsFolderArguments(id));

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    [InlineData("App\" /select,\"C:\\x")]
    [InlineData("/root")]
    [InlineData(@"..\..\Windows\System32\cmd.exe")]
    public void UnusableAppIdsGiveNoArguments(string? id) => Assert.Null(ShellLaunchPolicy.AppsFolderArguments(id));
}
