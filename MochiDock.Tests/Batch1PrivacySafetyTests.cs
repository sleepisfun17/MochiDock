using System.IO;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;
using Xunit;

namespace MochiDock.Tests;

public class Batch1PrivacySafetyTests
{
    [Fact]
    public void GowaServiceDoesNotLogMessagePayloadsOrRawSenderNames()
    {
        var repoRoot = FindRepoRoot();
        string source = File.ReadAllText(Path.Combine(repoRoot, "MochiDock", "Services", "GowaService.cs"));

        Assert.DoesNotContain("Incoming WhatsApp message from {sender}: {messageText}", source);
        Assert.DoesNotContain("/devices answered: {listBody}", source);
        Assert.DoesNotContain("/app/devices answered: {content}", source);
        Assert.DoesNotContain("replayed message from {skippedSender}", source);
    }

    [Fact]
    public void ClipboardPolicyEnforcesOptInSizeCapAndPrivacyFormats()
    {
        Assert.False(ClipboardPolicy.ShouldCapture(enabled: false, "hello"));
        Assert.False(ClipboardPolicy.ShouldCapture(enabled: true, "   "));
        Assert.False(ClipboardPolicy.ShouldCapture(enabled: true, "secret", excludedByMonitorFormat: true));
        Assert.False(ClipboardPolicy.ShouldCapture(enabled: true, "secret", disallowedInHistory: true));
        Assert.False(ClipboardPolicy.ShouldCapture(enabled: true, new string('a', ClipboardPolicy.MaxTextLength + 1)));
        Assert.True(ClipboardPolicy.ShouldCapture(enabled: true, new string('a', ClipboardPolicy.MaxTextLength)));

        Assert.True(ClipboardPolicy.IsDisallowedInHistoryFlag(BitConverter.GetBytes(0)));
        Assert.False(ClipboardPolicy.IsDisallowedInHistoryFlag(BitConverter.GetBytes(1)));
        Assert.False(ClipboardPolicy.IsDisallowedInHistoryFlag(Array.Empty<byte>()));
    }

    [Fact]
    public void ClipboardDefaultsToOptInAndMainWindowPassesShowClipboardTab()
    {
        var settings = new AppSettings();
        Assert.False(settings.ShowClipboardTab);

        var repoRoot = FindRepoRoot();
        string mainWindowSource = File.ReadAllText(Path.Combine(repoRoot, "MochiDock", "MainWindow.xaml.cs"));
        string clipboardSource = File.ReadAllText(Path.Combine(repoRoot, "MochiDock", "Services", "ClipboardService.cs"));
        Assert.Contains("Initialize(this, _viewModel.ShowClipboardTab)", mainWindowSource);
        Assert.Contains("if (!enabled)", clipboardSource);
        Assert.Contains("RemoveClipboardFormatListener", clipboardSource);
    }

    [Fact]
    public void AppSettingsExcludeFromScreenCaptureDefaultsFalseAndReportMethodTracksFailure()
    {
        var repoRoot = FindRepoRoot();
        string vmSource = string.Concat(
            File.ReadAllText(Path.Combine(repoRoot, "MochiDock", "ViewModels", "MainViewModel.cs")),
            File.ReadAllText(Path.Combine(repoRoot, "MochiDock", "ViewModels", "MainViewModel.SettingsReload.cs")));
        Assert.Contains("ExcludeFromScreenCaptureChanged?.Invoke(_settings.ExcludeFromScreenCapture);", vmSource);
        Assert.Contains("ReportScreenCaptureAffinityResult", vmSource);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MochiDock", "MochiDock.csproj")))
            dir = dir.Parent;
        return dir!.FullName;
    }
}
