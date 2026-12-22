using System.Net;
using System.Security.Cryptography;
using MochiDock.Services;

namespace MochiDock.Tests;

public sealed class YtDlpUpdaterTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "MochiDock-ytdlp-" + Guid.NewGuid().ToString("N"));
    private readonly Release _release = new();
    private DateTime _now = new(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private YtDlpUpdater Updater => new(new HttpClient(_release), _dir, () => _now);
    private byte[] Installed => File.ReadAllBytes(Path.Combine(_dir, "yt-dlp.exe"));

    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    private static byte[] Build(byte version) => Enumerable.Repeat(version, 20000).ToArray();

    private sealed class Release : HttpMessageHandler
    {
        public byte[] File = Build(1);
        public string? Hash;
        public bool Offline;
        public int Lists, Files;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (Offline) throw new HttpRequestException("offline");
            bool list = request.RequestUri!.AbsolutePath.EndsWith("SHA2-256SUMS");
            if (list) Lists++; else Files++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = list ? new StringContent($"{Hash ?? Convert.ToHexString(SHA256.HashData(File))}  yt-dlp.exe\n") : new ByteArrayContent(File),
            });
        }
    }

    [Fact]
    public async Task ItIsDownloadedOnceAndCheckedWeekly()
    {
        Assert.True(await Updater.UpdateAsync());
        Assert.Equal(Build(1), Installed);

        _release.File = Build(2);
        _now += TimeSpan.FromDays(6);
        Assert.False(await Updater.UpdateAsync());   // not due
        Assert.Equal(1, _release.Lists);

        _now += TimeSpan.FromDays(1);
        Assert.True(await Updater.UpdateAsync());
        Assert.Equal(Build(2), Installed);

        _now += TimeSpan.FromDays(7);
        Assert.False(await Updater.UpdateAsync());   // current: only the list is read
        Assert.Equal((3, 2), (_release.Lists, _release.Files));
        Assert.False(await Updater.UpdateAsync());
        Assert.Equal(3, _release.Lists);
    }

    [Fact]
    public async Task AFailedDownloadBringsTheCheckForward()
    {
        await Updater.UpdateAsync();
        _release.File = Build(2);
        _now += TimeSpan.FromMinutes(30);
        Assert.False(await Updater.UpdateAsync(afterFailure: true));
        _now += TimeSpan.FromMinutes(30);
        Assert.True(await Updater.UpdateAsync(afterFailure: true));
        Assert.Equal(Build(2), Installed);
    }

    [Fact]
    public async Task ABadOrMissingUpdateKeepsTheOldCopyAndStaysDue()
    {
        await Updater.UpdateAsync();
        _now += TimeSpan.FromDays(8);
        _release.File = Build(2);
        _release.Hash = new string('a', 64);
        Assert.False(await Updater.UpdateAsync());
        _release.Offline = true;
        Assert.False(await Updater.UpdateAsync());
        Assert.Equal(Build(1), Installed);

        (_release.Offline, _release.Hash) = (false, null);
        Assert.True(await Updater.UpdateAsync());
        Assert.Equal(Build(2), Installed);
        Assert.Empty(Directory.GetFiles(_dir, "*.download-*"));
    }

    [Fact]
    public async Task CancelingStopsTheDownload()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Updater.UpdateAsync(ct: cts.Token));
    }

    [Fact]
    public void OnlyTheOwnFolderIsOurs()
    {
        Assert.True(Updater.IsOwn(Path.Combine(_dir.ToUpperInvariant(), "yt-dlp.exe")));
        Assert.False(Updater.IsOwn(@"C:\Python\Scripts\yt-dlp.exe"));
    }
}
