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

    public static async Task<string?> EnsureYtDlpAsync(CancellationToken ct = default)
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var appDir = AppDomain.CurrentDomain.BaseDirectory;
        var existing = ToolLocator.FindYtDlp(appDir, localAppData, Environment.GetEnvironmentVariable("PATH"), File.Exists);
        if (!string.IsNullOrEmpty(existing)) return existing;

        var localFolder = Path.Combine(localAppData, "MochiDock");
        Directory.CreateDirectory(localFolder);
        var targetPath = Path.Combine(localFolder, "yt-dlp.exe");

        try
        {
            const string baseUrl = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/";
            var sums = await s_http.GetStringAsync(baseUrl + "SHA2-256SUMS", ct);
            var expected = YtDlpCommand.FindExpectedHash(sums, "yt-dlp.exe");
            var bytes = await s_http.GetByteArrayAsync(baseUrl + "yt-dlp.exe", ct);
            if (bytes.Length > 10000 && YtDlpCommand.HashMatches(bytes, expected))
            {
                var tempPath = targetPath + ".download-" + Guid.NewGuid().ToString("N");
                try
                {
                    await File.WriteAllBytesAsync(tempPath, bytes, ct);
                    File.Move(tempPath, targetPath, overwrite: true);
                }
                finally { if (File.Exists(tempPath)) File.Delete(tempPath); }
                return targetPath;
            }
            AppLog.Warn("Downloads", "yt-dlp download rejected: checksum missing or mismatched.");
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { AppLog.Warn("Downloads", ex); }

        return null;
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
