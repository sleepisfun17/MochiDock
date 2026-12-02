using System.IO;
using MochiDock.Core;
using MochiDock.Services;
using Xunit;

namespace MochiDock.Tests;

[Collection("UpdateInstaller")]
public class Batch4SecurityDownloadsTests
{
    [Fact]
    public void ToolLocatorFindsYtDlpInPreferredOrderIncludingPath()
    {
        string app = @"C:\App";
        string local = @"C:\Users\me\AppData\Local";
        string pathEnv = @"C:\Tools;""C:\Program Files\yt-dlp""";

        string? found = ToolLocator.FindYtDlp(app, local, pathEnv, p => p == @"C:\Program Files\yt-dlp\yt-dlp.exe");
        Assert.Equal(@"C:\Program Files\yt-dlp\yt-dlp.exe", found);

        string? missing = ToolLocator.FindYtDlp(app, local, pathEnv, _ => false);
        Assert.Null(missing);
    }

    [Fact]
    public void YtDlpCommandParsesFinalOutputPathAndValidatesDirectory()
    {
        var args = YtDlpCommand.BuildArguments("https://example.com/v", @"C:\Drops", audioOnly: true, ffmpegLocation: @"C:\Tools\ffmpeg.exe");
        Assert.Contains("--no-simulate", args);
        Assert.Contains("--print", args);
        Assert.Contains($"after_move:{YtDlpCommand.OutputPathPrefix}%(filepath)s", args);

        var fileArgs = YtDlpCommand.BuildArguments("https://example.com/v", @"C:\Drops", audioOnly: false, printToFilePath: @"C:\Drops\out.txt");
        Assert.Contains("--print-to-file", fileArgs);
        Assert.Contains(@"C:\Drops\out.txt", fileArgs);

        Assert.True(YtDlpCommand.TryParseOutputPath($"{YtDlpCommand.OutputPathPrefix}C:\\Drops\\song.mp3", out string parsed));
        Assert.Equal(@"C:\Drops\song.mp3", parsed);
        Assert.False(YtDlpCommand.TryParseOutputPath("[download] 100%", out _));

        Assert.True(YtDlpCommand.ValidateOutputInDirectory(@"C:\Drops\song.mp3", @"C:\Drops"));
        Assert.False(YtDlpCommand.ValidateOutputInDirectory(@"C:\Drops\..\Other\evil.exe", @"C:\Drops"));
        Assert.False(YtDlpCommand.ValidateOutputInDirectory(@"C:\Other\song.mp3", @"C:\Drops"));
    }

    [Fact]
    public void DeElevatedProcessLauncherFormatsWindowsCommandLinesSafely()
    {
        string cmd = DeElevatedProcessLauncher.FormatCommandLine(@"C:\Program Files\tool.exe", new[] { "simple", "has space", "quote\"here", @"trailing\", @"trailing path\" });
        Assert.Equal("\"C:\\Program Files\\tool.exe\" simple \"has space\" \"quote\\\"here\" trailing\\ \"trailing path\\\\\"", cmd);
    }

    [Fact]
    public void UpdateInstallerStagesUnderProgramDataAndRejectsOutsidePathsOnLaunch()
    {
        Assert.StartsWith(AppDataPaths.ProgramData, UpdateInstaller.Folder, StringComparison.OrdinalIgnoreCase);
        Assert.Throws<UpdateVerificationException>(() => UpdateInstaller.Launch(Path.Combine(Path.GetTempPath(), "evil.exe")));

        string legacyUpdates = Path.Combine(AppDataPaths.Local, "Updates");
        Directory.CreateDirectory(legacyUpdates);
        string stale = Path.Combine(legacyUpdates, "old-setup.exe");
        File.WriteAllText(stale, "old");

        UpdateInstaller.CleanUp();
        Assert.False(File.Exists(stale));
    }
}
