using System.IO;
using System.Net.Http;
using MochiDock.Core;

namespace MochiDock.Services;

/// <summary>
/// Downloads MochiDock's own yt-dlp.exe and keeps it current: sites change often, and an old copy stops working. The release's
/// SHA-256 list says whether the copy is current and must match a new download before it replaces anything, so a failed update always
/// leaves the old copy. A yt-dlp the user installed is never touched.
/// </summary>
public sealed class YtDlpUpdater(HttpClient http, string folder, Func<DateTime>? utcNow = null)
{
    public const string BaseUrl = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/";
    public static readonly TimeSpan CheckEvery = TimeSpan.FromDays(7);
    /// <summary>After a failed download the check is brought forward, but not at every failure in a row.</summary>
    public static readonly TimeSpan CheckAfterFailure = TimeSpan.FromHours(1);
    private static readonly TimeSpan ListTimeout = TimeSpan.FromSeconds(10);

    private readonly Func<DateTime> _utcNow = utcNow ?? (() => DateTime.UtcNow);

    public string OwnPath { get; } = Path.Combine(folder, "yt-dlp.exe");
    private string CheckedPath => OwnPath + ".checked";

    public bool IsOwn(string path) => string.Equals(Path.GetFullPath(path), Path.GetFullPath(OwnPath), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Downloads yt-dlp when there is no own copy, or replaces it when a newer one is out and a check is due. True when a new file
    /// was put in place.
    /// </summary>
    public async Task<bool> UpdateAsync(bool afterFailure = false, Action? downloading = null, CancellationToken ct = default)
    {
        bool exists = File.Exists(OwnPath);
        if (exists && !IsDue(afterFailure ? CheckAfterFailure : CheckEvery)) return false;
        try
        {
            string? expected;
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                timeout.CancelAfter(ListTimeout);   // a slow connection must not hold up a download that can run with the old copy
                expected = YtDlpCommand.FindExpectedHash(await http.GetStringAsync(BaseUrl + "SHA2-256SUMS", timeout.Token).ConfigureAwait(false), "yt-dlp.exe");
            }
            if (expected == null) { AppLog.Warn("Downloads", "The yt-dlp release has no checksum, so it was not used."); return false; }
            if (exists && YtDlpCommand.HashMatches(await File.ReadAllBytesAsync(OwnPath, ct).ConfigureAwait(false), expected)) { MarkChecked(); return false; }

            downloading?.Invoke();
            var bytes = await http.GetByteArrayAsync(BaseUrl + "yt-dlp.exe", ct).ConfigureAwait(false);
            if (bytes.Length <= 10000 || !YtDlpCommand.HashMatches(bytes, expected))
            {
                AppLog.Warn("Downloads", "yt-dlp download rejected: checksum missing or mismatched.");
                return false;
            }
            Directory.CreateDirectory(folder);
            string temp = OwnPath + ".download-" + Guid.NewGuid().ToString("N");
            try
            {
                await File.WriteAllBytesAsync(temp, bytes, ct).ConfigureAwait(false);
                File.Move(temp, OwnPath, overwrite: true);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            MarkChecked();
            AppLog.Info("Downloads", exists ? "yt-dlp was updated." : "yt-dlp was downloaded.");
            return true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) { AppLog.Warn("Downloads", ex); return false; }
    }

    private bool IsDue(TimeSpan every)
    {
        try
        {
            if (!File.Exists(CheckedPath)) return true;
            var since = _utcNow() - File.GetLastWriteTimeUtc(CheckedPath);
            return since >= every || since < TimeSpan.Zero;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return true; }
    }

    private void MarkChecked()
    {
        try
        {
            File.WriteAllText(CheckedPath, "");
            File.SetLastWriteTimeUtc(CheckedPath, _utcNow());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Warn("Downloads", ex); }
    }
}
