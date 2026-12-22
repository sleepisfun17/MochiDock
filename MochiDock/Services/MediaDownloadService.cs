using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MochiDock.Core;

namespace MochiDock.Services;

public sealed record MediaDownloadResult(int ExitCode, string? OutputPath);

/// <summary>Ensures yt-dlp is available (SHA-256 verified) and executes de-elevated media downloads.</summary>
public static class MediaDownloadService
{
    private static readonly Regex DestinationRegex = new(@"\[(?:download|ExtractAudio|Merger)\] Destination:\s+(.+)", RegexOptions.Compiled);

    public static string? FindFfmpegPath()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return ToolLocator.FindFfmpeg(AppDomain.CurrentDomain.BaseDirectory, localAppData, Environment.GetEnvironmentVariable("PATH"), File.Exists);
    }

    private static readonly HttpClient s_http = new() { Timeout = TimeSpan.FromSeconds(60) };

    private static readonly YtDlpUpdater s_updater = new(s_http, AppDataPaths.Local);

    /// <summary>The yt-dlp to use, or null. MochiDock's own copy is downloaded when none is installed and brought up to date about once a week.</summary>
    public static async Task<string?> EnsureYtDlpAsync(Action? updating = null, CancellationToken ct = default)
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var existing = ToolLocator.FindYtDlp(AppDomain.CurrentDomain.BaseDirectory, localAppData, Environment.GetEnvironmentVariable("PATH"), File.Exists);
        if (!string.IsNullOrEmpty(existing) && !s_updater.IsOwn(existing)) return existing;
        await s_updater.UpdateAsync(downloading: updating, ct: ct);
        return File.Exists(s_updater.OwnPath) ? s_updater.OwnPath : null;
    }

    /// <summary>After a failed download: updates MochiDock's own yt-dlp when a newer one is out, and returns advice to show, or null.</summary>
    public static async Task<string?> AdviceAfterFailureAsync(string ytdlpPath, CancellationToken ct = default)
    {
        if (!s_updater.IsOwn(ytdlpPath)) return "If other downloads fail too, update your yt-dlp.";
        return await s_updater.UpdateAsync(afterFailure: true, ct: ct) ? "yt-dlp was updated. Try again." : null;
    }

    public static async Task<MediaDownloadResult> DownloadAsync(
        string ytdlpPath,
        string url,
        string downloadDir,
        bool isAudio,
        string? ffmpegPath,
        Action<string> onStdout,
        Action<string> onStderr,
        Action<bool> onIndeterminate,
        CancellationToken ct = default)
    {
        string? lastDownloadedFile = null;
        int exitCode;

        void ProcessStdout(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            if (YtDlpCommand.TryParseOutputPath(line, out var parsedPath))
            {
                lastDownloadedFile = parsedPath;
                return;
            }
            var destMatch = DestinationRegex.Match(line);
            if (destMatch.Success && string.IsNullOrEmpty(lastDownloadedFile))
                lastDownloadedFile = destMatch.Groups[1].Value.Trim();
            onStdout(line);
        }

        void ProcessStderr(string line)
        {
            if (!string.IsNullOrEmpty(line)) onStderr(line);
        }

        if (DeElevatedProcessLauncher.IsElevated())
        {
            var streamArgs = YtDlpCommand.BuildArguments(url, downloadDir, isAudio, ffmpegPath);
            string streamCmdArgs = string.Join(" ", streamArgs.Select(QuoteArgument));
            bool usedPipe = false;
            exitCode = -1;

            try
            {
                using var piped = DeElevatedProcessLauncher.LaunchDeElevatedWithOutput(ytdlpPath, streamCmdArgs, downloadDir);
                using var reg = ct.Register(() => { try { piped.Kill(); } catch { } });
                usedPipe = true;
                onIndeterminate(true);

                var stdoutTask = Task.Run(async () =>
                {
                    if (piped.StandardOutput == null) return;
                    while (await piped.StandardOutput.ReadLineAsync() is { } line)
                        ProcessStdout(line);
                }, ct);
                var stderrTask = Task.Run(async () =>
                {
                    if (piped.StandardError == null) return;
                    while (await piped.StandardError.ReadLineAsync() is { } line)
                        ProcessStderr(line);
                }, ct);

                exitCode = await piped.WaitForExitAsync(ct);
                await Task.WhenAll(stdoutTask, stderrTask);
            }
            catch (System.ComponentModel.Win32Exception ex) when (!usedPipe)
            {
                AppLog.Warn("Downloads", ex);
                string outputMarkerPath = Path.Combine(downloadDir, ".ytdlp-out-" + Guid.NewGuid().ToString("N") + ".txt");
                var fallbackArgs = YtDlpCommand.BuildArguments(url, downloadDir, isAudio, ffmpegPath, outputMarkerPath);
                string fallbackCmdArgs = string.Join(" ", fallbackArgs.Select(QuoteArgument));
                onIndeterminate(true);
                try
                {
                    using var deElevated = DeElevatedProcessLauncher.LaunchDeElevated(ytdlpPath, fallbackCmdArgs, downloadDir);
                    using var reg = ct.Register(() => { try { deElevated.Kill(); } catch { } });
                    exitCode = await deElevated.WaitForExitAsync(ct);
                    if (File.Exists(outputMarkerPath))
                    {
                        var lines = await File.ReadAllLinesAsync(outputMarkerPath, ct);
                        lastDownloadedFile = lines.LastOrDefault(l => !string.IsNullOrWhiteSpace(l))?.Trim();
                    }
                }
                finally
                {
                    try { if (File.Exists(outputMarkerPath)) File.Delete(outputMarkerPath); } catch { }
                }
            }
            finally
            {
                onIndeterminate(false);
            }
        }
        else
        {
            var ytArgs = YtDlpCommand.BuildArguments(url, downloadDir, isAudio, ffmpegPath);
            var psi = new ProcessStartInfo
            {
                FileName = ytdlpPath,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            foreach (var a in ytArgs) psi.ArgumentList.Add(a);

            using var process = new Process { StartInfo = psi };
            using var reg = ct.Register(() => { try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { } });

            process.OutputDataReceived += (_, ea) => { if (!string.IsNullOrEmpty(ea.Data)) ProcessStdout(ea.Data); };
            process.ErrorDataReceived += (_, ea) => { if (!string.IsNullOrEmpty(ea.Data)) ProcessStderr(ea.Data); };

            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            await process.WaitForExitAsync(ct);
            process.WaitForExit();
            exitCode = process.ExitCode;
        }

        return new MediaDownloadResult(exitCode, lastDownloadedFile);
    }

    private static string QuoteArgument(string arg) =>
        DeElevatedProcessLauncher.FormatCommandLine("", new[] { arg })[3..];
}
