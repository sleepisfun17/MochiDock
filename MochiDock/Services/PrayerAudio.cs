using System.IO;
using System.Media;
using System.Windows;
using System.Windows.Media;

namespace MochiDock.Services;

public static class PrayerAudio
{
    private static readonly object Gate = new();
    private static SoundPlayer? _tonePlayer;
    private static MediaPlayer? _mediaPlayer;
    private static long _generation;
    private static bool _isPlaying;

    public static bool IsPlaying => _isPlaying;
    public static event Action? PlaybackStateChanged;

    public static void SetVolume(int volumePercent)
    {
        double vol = Math.Clamp(volumePercent, 0, 100) / 100.0;
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher != null && !dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(() => SetVolume(volumePercent));
            return;
        }
        lock (Gate)
        {
            if (_mediaPlayer != null) _mediaPlayer.Volume = vol;
        }
    }

    public static void Stop()
    {
        bool wasPlaying;
        MediaPlayer? mp;
        lock (Gate)
        {
            _generation++;
            wasPlaying = _isPlaying;
            _isPlaying = false;
            try { _tonePlayer?.Stop(); } catch (Exception ex) { System.Diagnostics.Debug.WriteLine("Prayer audio stop: " + ex.Message); }
            finally { _tonePlayer?.Dispose(); _tonePlayer = null; }
            mp = _mediaPlayer;
            _mediaPlayer = null;
        }
        if (mp != null)
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher != null && !dispatcher.CheckAccess())
            {
                dispatcher.BeginInvoke(() =>
                {
                    try { mp.Stop(); mp.Close(); } catch (Exception ex) { System.Diagnostics.Debug.WriteLine("Prayer media stop: " + ex.Message); }
                });
            }
            else
            {
                try { mp.Stop(); mp.Close(); } catch (Exception ex) { System.Diagnostics.Debug.WriteLine("Prayer media stop: " + ex.Message); }
            }
        }
        if (wasPlaying) NotifyState();
    }

    public static async Task PlayAsync(string mode, int volumePercent = 70, string? audioPath = null)
    {
        Stop();
        long generation;
        lock (Gate) generation = _generation;

        string normalized = MochiDock.Core.PrayerTime.NormalizeSound(mode);
        if (normalized == "Silent") return;

        int clampedVol = Math.Clamp(volumePercent, 0, 100);
        if (clampedVol <= 0) return;

        if (normalized == "Adzan" && !string.IsNullOrWhiteSpace(audioPath) && File.Exists(audioPath))
        {
            await PlayFileAsync(audioPath, clampedVol / 100.0, generation);
            return;
        }

        // Fall back to the synthesised Tone chime when mode is Tone or the Adzan file is missing.
        await PlayToneAsync(clampedVol / 100.0, generation);
    }

    private static Task PlayFileAsync(string path, double volume, long generation)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher == null) return Task.CompletedTask;
        var tcs = new TaskCompletionSource();
        dispatcher.BeginInvoke(() =>
        {
            try
            {
                lock (Gate) { if (generation != _generation) { tcs.SetResult(); return; } }
                var mp = new MediaPlayer { Volume = volume };
                mp.MediaEnded += (_, _) =>
                {
                    bool ended = false;
                    lock (Gate)
                    {
                        if (generation == _generation)
                        {
                            _mediaPlayer = null;
                            _isPlaying = false;
                            ended = true;
                        }
                    }
                    try { mp.Close(); } catch { }
                    if (ended) NotifyState();
                };
                mp.MediaFailed += (_, e) =>
                {
                    bool failed = false;
                    lock (Gate)
                    {
                        if (generation == _generation)
                        {
                            _mediaPlayer = null;
                            _isPlaying = false;
                            failed = true;
                        }
                    }
                    try { mp.Close(); } catch { }
                    AppLog.Warn("PrayerAudio", e.ErrorException ?? new IOException("Failed to play adzan audio."));
                    if (failed) NotifyState();
                };
                lock (Gate)
                {
                    if (generation != _generation) { mp.Close(); tcs.SetResult(); return; }
                    _mediaPlayer = mp;
                    _isPlaying = true;
                }
                mp.Open(new Uri(Path.GetFullPath(path), UriKind.Absolute));
                mp.Play();
                NotifyState();
                tcs.SetResult();
            }
            catch (Exception ex)
            {
                Stop();
                tcs.SetException(ex);
            }
        });
        return tcs.Task;
    }

    private static async Task PlayToneAsync(double volume, long generation)
    {
        byte[] wav = ScalePcm16Wav(MochiDock.Core.UiSounds.Pop(), volume);
        var player = new SoundPlayer(new MemoryStream(wav));
        try
        {
            await Task.Run(player.Load);
            lock (Gate)
            {
                if (generation != _generation) { player.Dispose(); return; }
                _tonePlayer = player;
                player.Play();
            }
        }
        catch { player.Dispose(); throw; }
    }

    private static byte[] ScalePcm16Wav(byte[] wav, double volume)
    {
        if (volume >= 0.999 || wav.Length < 44) return wav;
        var copy = (byte[])wav.Clone();
        for (int i = 44; i + 1 < copy.Length; i += 2)
        {
            short sample = (short)(copy[i] | (copy[i + 1] << 8));
            int scaled = (int)Math.Clamp(Math.Round(sample * volume), short.MinValue, short.MaxValue);
            copy[i] = (byte)(scaled & 0xFF);
            copy[i + 1] = (byte)((scaled >> 8) & 0xFF);
        }
        return copy;
    }

    private static void NotifyState()
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher != null && !dispatcher.CheckAccess())
            dispatcher.BeginInvoke(() => PlaybackStateChanged?.Invoke());
        else
            PlaybackStateChanged?.Invoke();
    }
}
