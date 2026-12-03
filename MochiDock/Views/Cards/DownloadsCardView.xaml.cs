using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using MochiDock.ViewModels;
using UserControl = System.Windows.Controls.UserControl;
using Clipboard = System.Windows.Clipboard;

namespace MochiDock.Views.Cards;

public partial class DownloadsCardView : UserControl
{
    private MainViewModel? ViewModel => DataContext as MainViewModel;
    private bool _isDownloading;
    private bool _isLoadingFormat;
    private string? _lastFilePath;
    private string _lastError = "";

    public DownloadsCardView()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            // Restore the format used last time.
            _isLoadingFormat = true;
            try
            {
                bool audio = ViewModel?.DownloadAudioFormat == true;
                FormatAudioRadio.IsChecked = audio;
                FormatVideoRadio.IsChecked = !audio;
            }
            finally { _isLoadingFormat = false; }
        };
    }

    private void Format_Changed(object sender, RoutedEventArgs e)
    {
        if (_isLoadingFormat || !IsLoaded || ViewModel == null) return;
        ViewModel.DownloadAudioFormat = FormatAudioRadio.IsChecked == true;
    }

    // Shows only the follow-up buttons that make sense for the last result.
    private void ShowResultActions(bool succeeded, bool failed)
    {
        OpenFolderButton.Visibility = succeeded ? Visibility.Visible : Visibility.Collapsed;
        RetryButton.Visibility = failed ? Visibility.Visible : Visibility.Collapsed;
        CopyErrorButton.Visibility = failed ? Visibility.Visible : Visibility.Collapsed;
        ResultActions.Visibility = succeeded || failed ? Visibility.Visible : Visibility.Collapsed;
        // An error reads as an error; every other state is quiet meta text.
        StatusLogText.SetResourceReference(TextBlock.ForegroundProperty, failed ? "IslandNegativeBrush" : "IslandMutedInkBrush");
    }

    private string GetDownloadDirectory() =>
        MochiDock.Core.YtDlpCommand.ResolveDownloadDirectory(
            ViewModel?.DownloadDirectory,
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var folder = GetDownloadDirectory();
            if (!string.IsNullOrEmpty(_lastFilePath) && File.Exists(_lastFilePath))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{Path.GetFullPath(_lastFilePath)}\"")
                {
                    UseShellExecute = true
                });
            }
            else
            {
                Directory.CreateDirectory(folder);
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Path.GetFullPath(folder)}\"")
                {
                    UseShellExecute = true
                });
            }
        }
        catch (Exception ex) { MochiDock.Services.AppLog.Warn("Downloads", ex); }
    }

    private void ChooseFolder_Click(object sender, RoutedEventArgs e)
    {
        var vm = ViewModel;
        if (vm == null) return;

        string currentDir = GetDownloadDirectory();
        Directory.CreateDirectory(currentDir);

        vm.IsEditingInDock = true;
        try
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog
            {
                Title = "Choose download folder",
                InitialDirectory = currentDir
            };
            if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(dialog.FolderName))
                vm.DownloadDirectory = dialog.FolderName;
        }
        finally
        {
            vm.IsEditingInDock = false;
        }
    }

    private void ResetFolder_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel != null)
            ViewModel.DownloadDirectory = "";
    }

    private void Retry_Click(object sender, RoutedEventArgs e) => StartDownload_Click(sender, e);

    private void CopyError_Click(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetText(string.IsNullOrWhiteSpace(_lastError) ? StatusLogText.Text : _lastError); }
        catch (Exception ex) { MochiDock.Services.AppLog.Warn("Downloads", ex); }
    }

    private void PasteUrl_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (Clipboard.ContainsText())
            {
                var txt = Clipboard.GetText()?.Trim();
                if (!string.IsNullOrEmpty(txt) && (txt.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || txt.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
                {
                    UrlTextBox.Text = txt;
                }
            }
        }
        catch (Exception ex) { MochiDock.Services.AppLog.Warn("Downloads", ex); }
    }

    private async void StartDownload_Click(object sender, RoutedEventArgs e)
    {
        if (_isDownloading) return;
        if (!MochiDock.Core.YtDlpCommand.TryParseUrl(UrlTextBox.Text, out var url))
        {
            StatusTitleText.Text = "Please enter a valid http(s) media URL";
            return;
        }

        _isDownloading = true;
        _lastError = "";
        _lastFilePath = null;
        ShowResultActions(false, false);
        DownloadButton.IsEnabled = false;
        DownloadProgressBar.Value = 0;
        StatusPercentText.Text = "0%";
        StatusTitleText.Text = "Preparing download...";
        StatusLogText.Text = "Checking yt-dlp binary...";

        try
        {
            var ytdlpPath = await EnsureYtDlpAsync();
            if (string.IsNullOrEmpty(ytdlpPath) || !File.Exists(ytdlpPath))
            {
                StatusTitleText.Text = "yt-dlp not available";
                StatusLogText.Text = "Could not find or download yt-dlp.exe. Please install yt-dlp or check internet connection.";
                _lastError = StatusLogText.Text;
                ShowResultActions(false, true);
                _isDownloading = false;
                DownloadButton.IsEnabled = true;
                return;
            }

            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var downloadDir = GetDownloadDirectory();
            Directory.CreateDirectory(downloadDir);

            bool isAudio = FormatAudioRadio.IsChecked == true;
            var ffmpegPath = MochiDock.Core.ToolLocator.FindFfmpeg(AppDomain.CurrentDomain.BaseDirectory, localAppData, Environment.GetEnvironmentVariable("PATH"), File.Exists);
            if (ffmpegPath == null && MochiDock.Core.YtDlpCommand.RequiresFfmpeg(isAudio))
            {
                StatusTitleText.Text = "ffmpeg required";
                StatusLogText.Text = MochiDock.Core.ToolLocator.FfmpegMissingMessage;
                _lastError = StatusLogText.Text;
                ShowResultActions(false, true);
                return;
            }

            StatusTitleText.Text = isAudio ? "Downloading audio..." : "Downloading video...";
            StatusLogText.Text = "Connecting to source...";
            ViewModel?.UpdateDownloadNotice(isAudio ? "Downloading audio…" : "Downloading video…");

            string? lastDownloadedFile = null;
            int exitCode;

            bool ApplyProgressOrStageLine(string line)
            {
                if (MochiDock.Core.YtDlpCommand.TryParseProgress(line, out double pct, out string detail))
                {
                    DownloadProgressBar.IsIndeterminate = false;
                    DownloadProgressBar.Value = pct;
                    StatusPercentText.Text = $"{pct:F0}%";
                    StatusLogText.Text = detail;
                    ViewModel?.UpdateDownloadNotice($"Downloading {pct:F0}%");
                    return true;
                }
                if (MochiDock.Core.YtDlpCommand.TryParseStage(line, out string stageTitle, out string capsuleText))
                {
                    StatusTitleText.Text = stageTitle;
                    StatusLogText.Text = stageTitle;
                    ViewModel?.UpdateDownloadNotice(capsuleText);
                    return true;
                }
                return false;
            }

            void HandleStdoutLine(string line)
            {
                if (string.IsNullOrEmpty(line)) return;
                if (MochiDock.Core.YtDlpCommand.TryParseOutputPath(line, out var parsedPath))
                {
                    lastDownloadedFile = parsedPath;
                    return;
                }
                Dispatcher.BeginInvoke(() =>
                {
                    if (!ApplyProgressOrStageLine(line))
                    {
                        StatusLogText.Text = line;
                    }

                    var destMatch = Regex.Match(line, @"\[(?:download|ExtractAudio|Merger)\] Destination:\s+(.+)");
                    if (destMatch.Success && string.IsNullOrEmpty(lastDownloadedFile))
                    {
                        lastDownloadedFile = destMatch.Groups[1].Value.Trim();
                    }
                });
            }

            void HandleStderrLine(string line)
            {
                if (string.IsNullOrEmpty(line)) return;
                Dispatcher.BeginInvoke(() =>
                {
                    ApplyProgressOrStageLine(line);
                    if (line.Contains("ERROR", StringComparison.OrdinalIgnoreCase))
                    {
                        StatusLogText.Text = line;
                        _lastError = line;
                    }
                });
            }

            if (MochiDock.Services.DeElevatedProcessLauncher.IsElevated())
            {
                var streamArgs = MochiDock.Core.YtDlpCommand.BuildArguments(url, downloadDir, isAudio, ffmpegPath);
                string streamCmdArgs = string.Join(" ", streamArgs.Select(QuoteArgument));
                bool usedPipe = false;
                exitCode = -1;

                try
                {
                    using var piped = MochiDock.Services.DeElevatedProcessLauncher.LaunchDeElevatedWithOutput(ytdlpPath, streamCmdArgs, downloadDir);
                    usedPipe = true;
                    DownloadProgressBar.IsIndeterminate = true;
                    StatusPercentText.Text = "…";

                    var stdoutTask = Task.Run(async () =>
                    {
                        if (piped.StandardOutput == null) return;
                        while (await piped.StandardOutput.ReadLineAsync() is { } line)
                            HandleStdoutLine(line);
                    });
                    var stderrTask = Task.Run(async () =>
                    {
                        if (piped.StandardError == null) return;
                        while (await piped.StandardError.ReadLineAsync() is { } line)
                            HandleStderrLine(line);
                    });

                    exitCode = await piped.WaitForExitAsync();
                    await Task.WhenAll(stdoutTask, stderrTask);
                }
                catch (System.ComponentModel.Win32Exception ex) when (!usedPipe)
                {
                    MochiDock.Services.AppLog.Warn("Downloads", ex);
                    string outputMarkerPath = Path.Combine(downloadDir, ".ytdlp-out-" + Guid.NewGuid().ToString("N") + ".txt");
                    var fallbackArgs = MochiDock.Core.YtDlpCommand.BuildArguments(url, downloadDir, isAudio, ffmpegPath, outputMarkerPath);
                    string fallbackCmdArgs = string.Join(" ", fallbackArgs.Select(QuoteArgument));
                    DownloadProgressBar.IsIndeterminate = true;
                    StatusPercentText.Text = "…";
                    try
                    {
                        using var deElevated = MochiDock.Services.DeElevatedProcessLauncher.LaunchDeElevated(ytdlpPath, fallbackCmdArgs, downloadDir);
                        exitCode = await deElevated.WaitForExitAsync();
                        if (File.Exists(outputMarkerPath))
                        {
                            var lines = await File.ReadAllLinesAsync(outputMarkerPath);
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
                    DownloadProgressBar.IsIndeterminate = false;
                }
            }
            else
            {
                var ytArgs = MochiDock.Core.YtDlpCommand.BuildArguments(url, downloadDir, isAudio, ffmpegPath);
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

                process.OutputDataReceived += (_, ea) =>
                {
                    if (!string.IsNullOrEmpty(ea.Data))
                        HandleStdoutLine(ea.Data);
                };

                process.ErrorDataReceived += (_, ea) =>
                {
                    if (!string.IsNullOrEmpty(ea.Data))
                        HandleStderrLine(ea.Data);
                };

                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();

                await process.WaitForExitAsync();
                process.WaitForExit();
                exitCode = process.ExitCode;
            }

            if (exitCode == 0)
            {
                bool validOutput = MochiDock.Core.YtDlpCommand.ValidateOutputInDirectory(lastDownloadedFile, downloadDir) && File.Exists(lastDownloadedFile);
                StatusTitleText.Text = "Download Complete!";
                ViewModel?.ShowSurprisedMoment();
                DownloadProgressBar.Value = 100;
                StatusPercentText.Text = "100%";
                if (validOutput)
                {
                    _lastFilePath = lastDownloadedFile;
                    StatusLogText.Text = "File dropped onto File Shelf.";
                    ViewModel?.FileShelfService?.AddFile(lastDownloadedFile!);
                }
                else
                {
                    StatusLogText.Text = "Download finished, but the output file path could not be verified.";
                }
                ViewModel?.CompleteDownloadNotice(succeeded: true);
            }
            else
            {
                StatusTitleText.Text = "Download failed";
                if (string.IsNullOrWhiteSpace(_lastError)) _lastError = "yt-dlp exited with code " + exitCode + ". Last output: " + StatusLogText.Text;
                StatusLogText.Text = _lastError;
                ViewModel?.CompleteDownloadNotice(succeeded: false);
            }
            ShowResultActions(exitCode == 0, exitCode != 0);
        }
        catch (Exception ex)
        {
            MochiDock.Services.AppLog.Warn("Downloads", ex);
            StatusTitleText.Text = "Download error";
            StatusLogText.Text = ex.Message;
            _lastError = ex.Message;
            ViewModel?.CompleteDownloadNotice(succeeded: false);
            ShowResultActions(false, true);
        }
        finally
        {
            _isDownloading = false;
            DownloadButton.IsEnabled = true;
        }
    }

    private static string QuoteArgument(string arg) =>
        MochiDock.Services.DeElevatedProcessLauncher.FormatCommandLine("", new[] { arg })[3..];

    private static async Task<string?> EnsureYtDlpAsync()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var appDir = AppDomain.CurrentDomain.BaseDirectory;
        var existing = MochiDock.Core.ToolLocator.FindYtDlp(appDir, localAppData, Environment.GetEnvironmentVariable("PATH"), File.Exists);
        if (!string.IsNullOrEmpty(existing)) return existing;

        var localFolder = Path.Combine(localAppData, "MochiDock");
        Directory.CreateDirectory(localFolder);
        var targetPath = Path.Combine(localFolder, "yt-dlp.exe");

        // Try download standalone binary from GitHub releases (SHA-256 verified)
        try
        {
            using var client = new HttpClient();
            client.Timeout = TimeSpan.FromSeconds(60);
            const string baseUrl = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/";
            var sums = await client.GetStringAsync(baseUrl + "SHA2-256SUMS");
            var expected = MochiDock.Core.YtDlpCommand.FindExpectedHash(sums, "yt-dlp.exe");
            var bytes = await client.GetByteArrayAsync(baseUrl + "yt-dlp.exe");
            if (bytes.Length > 10000 && MochiDock.Core.YtDlpCommand.HashMatches(bytes, expected))
            {
                var tempPath = targetPath + ".download-" + Guid.NewGuid().ToString("N");
                try
                {
                    await File.WriteAllBytesAsync(tempPath, bytes);
                    File.Move(tempPath, targetPath, overwrite: true);
                }
                finally { if (File.Exists(tempPath)) File.Delete(tempPath); }
                return targetPath;
            }
            MochiDock.Services.AppLog.Warn("Downloads", "yt-dlp download rejected: checksum missing or mismatched.");
        }
        catch (Exception ex) { MochiDock.Services.AppLog.Warn("Downloads", ex); }

        return null;
    }
}

