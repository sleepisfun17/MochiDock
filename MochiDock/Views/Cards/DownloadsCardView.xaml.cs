using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using MochiDock.Services;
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
    private CancellationTokenSource? _downloadCts;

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
                MochiDock.Services.ShellLauncher.RevealFile(Path.GetFullPath(_lastFilePath));
            }
            else
            {
                Directory.CreateDirectory(folder);
                MochiDock.Services.ShellLauncher.OpenFolder(Path.GetFullPath(folder));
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
                    return;
                }
            }
            if (!_isDownloading)
            {
                StatusTitleText.SetResourceReference(TextBlock.ForegroundProperty, "IslandMutedInkBrush");
                StatusTitleText.Text = "Clipboard does not contain an http(s) URL";
            }
        }
        catch (Exception ex)
        {
            MochiDock.Services.AppLog.Warn("Downloads", ex);
            if (!_isDownloading)
            {
                StatusTitleText.SetResourceReference(TextBlock.ForegroundProperty, "IslandMutedInkBrush");
                StatusTitleText.Text = "Could not read clipboard — paste manually";
            }
        }
    }

    private void CancelDownload_Click(object sender, RoutedEventArgs e)
    {
        _downloadCts?.Cancel();
    }

    private void StartDownload_Click(object sender, RoutedEventArgs e) => MochiDock.Services.UiAsync.Fire(async () =>
    {
        if (_isDownloading) return;
        if (!MochiDock.Core.YtDlpCommand.TryParseUrl(UrlTextBox.Text, out var url))
        {
            StatusTitleText.SetResourceReference(TextBlock.ForegroundProperty, "IslandNegativeBrush");
            StatusTitleText.Text = "Please enter a valid http(s) media URL";
            return;
        }

        _isDownloading = true;
        _lastError = "";
        _lastFilePath = null;
        _downloadCts?.Dispose();
        _downloadCts = new CancellationTokenSource();
        var ct = _downloadCts.Token;
        ShowResultActions(false, false);
        DownloadButton.IsEnabled = false;
        CancelButton.Visibility = Visibility.Visible;
        DownloadProgressBar.Visibility = Visibility.Visible;
        DownloadProgressBar.Value = 0;
        StatusPercentText.Text = "0%";
        StatusTitleText.SetResourceReference(TextBlock.ForegroundProperty, "IslandInkBrush");
        StatusTitleText.Text = "Preparing download...";
        StatusLogText.Text = "Checking yt-dlp binary...";

        try
        {
            var ytdlpPath = await MediaDownloadService.EnsureYtDlpAsync(() => Dispatcher.BeginInvoke(() => { if (_isDownloading) StatusLogText.Text = "Downloading the latest yt-dlp..."; }), ct);
            if (string.IsNullOrEmpty(ytdlpPath) || !File.Exists(ytdlpPath))
            {
                StatusTitleText.Text = "yt-dlp not available";
                StatusLogText.Text = "Could not find or download yt-dlp.exe. Please install yt-dlp or check internet connection.";
                _lastError = StatusLogText.Text;
                ShowResultActions(false, true);
                return;
            }

            var downloadDir = GetDownloadDirectory();
            Directory.CreateDirectory(downloadDir);

            bool isAudio = FormatAudioRadio.IsChecked == true;
            var ffmpegPath = MediaDownloadService.FindFfmpegPath();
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
            ViewModel?.UpdateDownloadNotice(isAudio ? "Downloading audio" : "Downloading video", "Connecting…");

            bool ApplyProgressOrStageLine(string line)
            {
                if (MochiDock.Core.YtDlpCommand.TryParseProgress(line, out double pct, out string detail))
                {
                    DownloadProgressBar.IsIndeterminate = false;
                    DownloadProgressBar.Value = pct;
                    StatusPercentText.Text = $"{pct:F0}%";
                    StatusLogText.Text = detail;
                    ViewModel?.UpdateDownloadNotice(isAudio ? "Downloading audio" : "Downloading video", detail, pct / 100);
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

            var result = await MediaDownloadService.DownloadAsync(
                ytdlpPath,
                url,
                downloadDir,
                isAudio,
                ffmpegPath,
                line => Dispatcher.BeginInvoke(() => { if (!ApplyProgressOrStageLine(line)) StatusLogText.Text = line; }),
                line => Dispatcher.BeginInvoke(() =>
                {
                    ApplyProgressOrStageLine(line);
                    if (line.Contains("ERROR", StringComparison.OrdinalIgnoreCase))
                    {
                        StatusLogText.Text = line;
                        _lastError = line;
                    }
                }),
                indeterminate => Dispatcher.BeginInvoke(() =>
                {
                    DownloadProgressBar.IsIndeterminate = indeterminate;
                    if (indeterminate) StatusPercentText.Text = "…";
                }),
                ct);

            if (result.ExitCode == 0)
            {
                bool validOutput = MochiDock.Core.YtDlpCommand.ValidateOutputInDirectory(result.OutputPath, downloadDir) && File.Exists(result.OutputPath);
                StatusTitleText.Text = "Download Complete!";
                ViewModel?.ShowSurprisedMoment();
                DownloadProgressBar.Value = 100;
                StatusPercentText.Text = "100%";
                if (validOutput)
                {
                    _lastFilePath = result.OutputPath;
                    StatusLogText.Text = "File dropped onto the File shelf.";
                    ViewModel?.FileShelfService?.AddFile(result.OutputPath!);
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
                if (string.IsNullOrWhiteSpace(_lastError)) _lastError = "yt-dlp exited with code " + result.ExitCode + ". Last output: " + StatusLogText.Text;
                StatusLogText.Text = _lastError;
                ViewModel?.CompleteDownloadNotice(succeeded: false);
                if (await MediaDownloadService.AdviceAfterFailureAsync(ytdlpPath, ct) is { } advice)
                    StatusLogText.Text = advice + " " + _lastError;
            }
            ShowResultActions(result.ExitCode == 0, result.ExitCode != 0);
        }
        catch (OperationCanceledException)
        {
            StatusTitleText.Text = "Download canceled";
            StatusLogText.Text = "The download was canceled.";
            StatusPercentText.Text = "";
            ShowResultActions(false, false);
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
            _downloadCts?.Dispose();
            _downloadCts = null;
            _isDownloading = false;
            DownloadButton.IsEnabled = true;
            CancelButton.Visibility = Visibility.Collapsed;
            DownloadProgressBar.IsIndeterminate = false;
            DownloadProgressBar.Visibility = Visibility.Collapsed;
        }
    }, "Downloads");
}

