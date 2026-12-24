using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using MochiDock.Core;
using MochiDock.ViewModels;
using UserControl = System.Windows.Controls.UserControl;
using DragEventArgs = System.Windows.DragEventArgs;
using DataFormats = System.Windows.DataFormats;
using DragDropEffects = System.Windows.DragDropEffects;

namespace MochiDock.Views.Cards;

public partial class ScriptCardView : UserControl
{
    private MainViewModel? _subscribedVm;
    private bool _syncingCaptureCheck;
    private readonly DispatcherTimer _scrollTimer;
    private bool _isPlaying;
    private long _lastTickTimestamp;
    private int _wordCount;

    public ScriptCardView()
    {
        InitializeComponent();
        _scrollTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(40)
        };
        _scrollTimer.Tick += ScrollTimer_Tick;

        Loaded += (_, _) => Attach();
        Unloaded += (_, _) => Detach();
    }

    private MainViewModel? ViewModel => DataContext as MainViewModel;

    private void Attach()
    {
        if (!ReferenceEquals(_subscribedVm, ViewModel))
        {
            if (_subscribedVm != null) _subscribedVm.PropertyChanged -= OnViewModelPropertyChanged;
            _subscribedVm = ViewModel;
            if (_subscribedVm != null) _subscribedVm.PropertyChanged += OnViewModelPropertyChanged;
        }
        SyncExcludeCaptureCheck();
        if (ViewModel != null)
        {
            WpmSlider.Value = ViewModel.ScriptWpm > 0 ? ViewModel.ScriptWpm : MochiDock.Core.ScriptReaderEngine.DefaultWpm;
        }
        UpdateWordCount();
    }

    private void Detach()
    {
        if (_subscribedVm != null)
        {
            _subscribedVm.PropertyChanged -= OnViewModelPropertyChanged;
            _subscribedVm = null;
        }
        _scrollTimer.Stop();
        _isPlaying = false;
        UpdatePlayButton();
    }

    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.ExcludeFromScreenCapture) or nameof(MainViewModel.IsScreenCaptureExclusionUnavailable))
            SyncExcludeCaptureCheck();
    }

    private void SyncExcludeCaptureCheck()
    {
        if (ViewModel == null || ExcludeCaptureCheck == null) return;
        _syncingCaptureCheck = true;
        try
        {
            ExcludeCaptureCheck.IsChecked = ViewModel.ExcludeFromScreenCapture;
            ExcludeCaptureCheck.ToolTip = ViewModel.IsScreenCaptureExclusionUnavailable
                ? ViewModel.ScreenCaptureExclusionStatus
                : "Hide the dock from screen sharing and recording (OBS, Teams, Zoom). Same switch as Settings, General, Exclude from screen capture.";
        }
        finally { _syncingCaptureCheck = false; }
    }

    private void PlayPause_Click(object sender, RoutedEventArgs e)
    {
        _isPlaying = !_isPlaying;
        if (_isPlaying)
        {
            _lastTickTimestamp = Stopwatch.GetTimestamp();
            _scrollTimer.Start();
        }
        else
        {
            _scrollTimer.Stop();
        }
        UpdatePlayButton();
    }

    private void UpdatePlayButton()
    {
        PlayPauseIcon.Text = _isPlaying ? "⏸" : "▶";
    }

    private void ResetScroll_Click(object sender, RoutedEventArgs e)
    {
        _scrollTimer.Stop();
        _isPlaying = false;
        UpdatePlayButton();
        PrompterScrollViewer.ScrollToTop();
    }

    private void ScrollTimer_Tick(object? sender, EventArgs e)
    {
        if (!_isPlaying) return;
        long now = Stopwatch.GetTimestamp();
        double elapsedSeconds = _lastTickTimestamp == 0
            ? _scrollTimer.Interval.TotalSeconds
            : Math.Clamp(Stopwatch.GetElapsedTime(_lastTickTimestamp, now).TotalSeconds, 0.0, 0.25);
        _lastTickTimestamp = now;

        int wpm = (int)WpmSlider.Value;
        double pixels = ScriptReaderEngine.ComputeScrollStep(PrompterScrollViewer.ScrollableHeight, _wordCount, wpm, elapsedSeconds);
        double newOffset = PrompterScrollViewer.VerticalOffset + pixels;

        if (newOffset >= PrompterScrollViewer.ScrollableHeight)
        {
            PrompterScrollViewer.ScrollToVerticalOffset(PrompterScrollViewer.ScrollableHeight);
            _scrollTimer.Stop();
            _isPlaying = false;
            UpdatePlayButton();
        }
        else
        {
            PrompterScrollViewer.ScrollToVerticalOffset(newOffset);
        }
    }

    private void WpmSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (WpmText == null) return;
        int wpm = (int)e.NewValue;
        WpmText.Text = $"{wpm} WPM";
        if (ViewModel != null)
        {
            ViewModel.ScriptWpm = wpm;
        }
        UpdateWordCount();
    }

    private void ScriptTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        UpdateWordCount();
    }

    private void UpdateWordCount()
    {
        if (ReadingEstimateText == null) return;
        string text = ScriptTextBox.Text ?? string.Empty;
        var words = text.Split(new[] { ' ', '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        int wordCount = words.Length;
        _wordCount = wordCount;
        int wpm = (int)WpmSlider.Value;
        var duration = ScriptReaderEngine.CalculateReadingTime(wordCount, wpm);

        ReadingEstimateText.Text = $"{(int)duration.TotalMinutes}m {duration.Seconds:D2}s ({wordCount} words)";
    }

    private void ClearText_Click(object sender, RoutedEventArgs e)
    {
        ScriptTextBox.Text = string.Empty;
        ResetScroll_Click(sender, e);
    }

    private void ExcludeCaptureCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncingCaptureCheck || ViewModel == null) return;
        ViewModel.ExcludeFromScreenCapture = ExcludeCaptureCheck.IsChecked == true;
    }

    private void ScriptArea_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
        e.Handled = true;
    }

    private void ScriptArea_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            var files = (string[])e.Data.GetData(DataFormats.FileDrop);
            if (files != null && files.Length > 0)
            {
                LoadFile(files[0]);
            }
        }
        e.Handled = true;
    }

    /// <summary>Shows the text of a dropped file; other kinds of file are ignored.</summary>
    internal void LoadFile(string file)
    {
        if (Path.GetExtension(file).ToLowerInvariant() is not (".txt" or ".md" or ".rtf" or ".srt")) return;
        try
        {
            ScriptTextBox.Text = ScriptReaderEngine.CleanScript(File.ReadAllText(file));
            ResetScroll_Click(this, new RoutedEventArgs());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { MochiDock.Services.AppLog.Warn("Script", ex); }
    }
}

