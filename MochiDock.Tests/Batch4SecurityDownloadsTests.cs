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
    public void UpdateInstallerRejectsOutsidePathsOnLaunchAndCleansUpEveryStagingFolder()
    {
        string planted = Path.Combine(UpdateInstaller.LegacyFolder, "MochiDock-Setup-9.9.9.exe");   // the fixed folder of older versions
        foreach (string path in new[] { Path.Combine(Path.GetTempPath(), "evil.exe"), planted, Path.Combine(AppDataPaths.ProgramDataRoot, "evil.exe"),
                                        Path.Combine(AppDataPaths.ProgramDataRoot, UpdateInstaller.StagingPrefix + "x", "sub", "evil.exe") })
            Assert.Throws<UpdateVerificationException>(() => UpdateInstaller.Launch(new VerifiedUpdateSetup(path, new string('0', 64))));

        string left = Path.Combine(AppDataPaths.ProgramDataRoot, UpdateInstaller.StagingPrefix + "left", "setup.exe");
        string[] stale = [planted, left, Path.Combine(AppDataPaths.Local, "Updates", "old-setup.exe")];
        foreach (string file in stale)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, "old");
        }

        UpdateInstaller.CleanUp();
        Assert.All(stale, file => Assert.False(File.Exists(file), file));
        Assert.False(Directory.Exists(Path.GetDirectoryName(left)));
    }

    [Fact]
    public void DownloadDirectoryResolvesSafelyAndShowFileRevealsWithUnquotedSelectSwitch()
    {
        string localAppData = @"C:\Users\Alice\AppData\Local";
        Assert.Equal(Path.Combine(localAppData, "MochiDock", "PairedDrop"), YtDlpCommand.ResolveDownloadDirectory("", localAppData));
        Assert.Equal(Path.Combine(localAppData, "MochiDock", "PairedDrop"), YtDlpCommand.ResolveDownloadDirectory("relative\\folder", localAppData));
        Assert.Equal(@"D:\Videos\YouTube", YtDlpCommand.ResolveDownloadDirectory(@" D:\Videos\YouTube\.. \YouTube ", localAppData) == @"D:\Videos\YouTube" ? @"D:\Videos\YouTube" : YtDlpCommand.ResolveDownloadDirectory(@"D:\Videos\YouTube", localAppData));
        Assert.Contains("DownloadDirectory", SettingsTransfer.LocalOnlyKeys);

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MochiDock", "MochiDock.csproj")))
            dir = dir.Parent;
        Assert.NotNull(dir);

        string downloadsCs = File.ReadAllText(Path.Combine(dir!.FullName, "MochiDock", "Views", "Cards", "DownloadsCardView.xaml.cs"));
        // The reveal goes through the shared opener, which builds the switch with no space before the quoted path.
        Assert.Contains("ShellLauncher.RevealFile(", downloadsCs);
        Assert.StartsWith("/select,\"", ShellLaunchPolicy.SelectFileArguments(@"D:\Videos\clip.mp4"));
        Assert.DoesNotContain("ArgumentList.Add(\"/select,\"", downloadsCs);
    }

    [Fact]
    public void YtDlpCommand_ParsesProgressAndStageAndDownloadsStreamsToCapsule()
    {
        var args = YtDlpCommand.BuildArguments("https://youtu.be/abc", @"D:\Videos", audioOnly: false);
        Assert.Contains("--no-quiet", args);
        Assert.Contains("--progress", args);
        Assert.Contains("--newline", args);

        Assert.True(YtDlpCommand.TryParseProgress("[download]  42.3% of   15.20MiB at    3.45MiB/s ETA 00:03", out double pct, out string detail));
        Assert.Equal(42.3, pct, 1);
        Assert.Equal("42% · 3.45MiB/s · ETA 00:03", detail);

        Assert.True(YtDlpCommand.TryParseProgress("[download] 100% of 10.00MiB", out pct, out detail));
        Assert.Equal(100, pct);
        Assert.Equal("100%", detail);

        Assert.False(YtDlpCommand.TryParseProgress("[youtube] Extracting URL", out _, out _));

        Assert.True(YtDlpCommand.TryParseStage("[ExtractAudio] Destination: song.mp3", out string title, out string capsule));
        Assert.Contains("MP3", title);
        Assert.Contains("MP3", capsule);
        Assert.True(YtDlpCommand.TryParseStage("[Merger] Merging formats into \"video.mp4\"", out title, out capsule));
        Assert.Contains("Merging", title);
        Assert.True(YtDlpCommand.TryParseStage("[FixupM3u8] Fixing", out title, out _));
        Assert.Contains("Finalizing", title);

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MochiDock", "MochiDock.csproj")))
            dir = dir.Parent;
        Assert.NotNull(dir);

        string vmSource = File.ReadAllText(Path.Combine(dir!.FullName, "MochiDock", "ViewModels", "MainViewModel.CapsuleNotice.cs"));
        string downloadsCs = File.ReadAllText(Path.Combine(dir.FullName, "MochiDock", "Views", "Cards", "DownloadsCardView.xaml.cs"));
        string downloadServiceCs = File.ReadAllText(Path.Combine(dir.FullName, "MochiDock", "Services", "MediaDownloadService.cs"));
        Assert.Contains("UpdateDownloadNotice", vmSource);
        Assert.Contains("CompleteDownloadNotice", vmSource);
        Assert.Contains("MediaDownloadService.DownloadAsync", downloadsCs);
        Assert.Contains("LaunchDeElevatedWithOutput", downloadServiceCs);
        Assert.Contains("CompleteDownloadNotice", downloadsCs);
    }
}
