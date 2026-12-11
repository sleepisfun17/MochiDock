using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;
using Xunit;

namespace MochiDock.Tests;

[Collection(TestCollections.SettingsFile)]
public class Batch2SettingsCredentialsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mochidock-batch2-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
    }

    sealed class PlainProtector : ISecretProtector
    {
        public byte[] Protect(byte[] plain) => plain.Select(b => (byte)(b ^ 0x5A)).ToArray();
        public byte[] Unprotect(byte[] sealedBytes) => sealedBytes.Select(b => (byte)(b ^ 0x5A)).ToArray();
    }

    sealed class EmptyHttpHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }

    sealed class NullSessionFactory : IImapSessionFactory
    {
        public Task<IImapSession> ConnectAsync(ImapAccount account, string password, CancellationToken ct) =>
            throw new NotImplementedException();
    }

    [Fact]
    public void ReadImportNormalizesNullCollectionsAndRejectsMalformedImapAccount()
    {
        Directory.CreateDirectory(_dir);
        string validPath = Path.Combine(_dir, "valid-nulls.json");
        File.WriteAllText(validPath, """
        {
          "ImapAccounts": null,
          "OutlookTrackedFolders": null,
          "FxPairs": null,
          "TaskbarBlockOrder": null,
          "WhatsAppAccountAliases": null,
          "WindowSizePresets": null
        }
        """);

        var imported = SettingsService.ReadImport(validPath);
        Assert.NotNull(imported.Settings.ImapAccounts);
        Assert.NotNull(imported.Settings.OutlookTrackedFolders);
        Assert.Equal(3, imported.Settings.FxPairs.Count);
        Assert.NotNull(imported.Settings.TaskbarBlockOrder);
        Assert.NotNull(imported.Settings.WhatsAppAccountAliases);
        Assert.NotNull(imported.Settings.WindowSizePresets);

        string badImapPath = Path.Combine(_dir, "bad-imap.json");
        File.WriteAllText(badImapPath, """
        {
          "ImapAccounts": [ { "Address": "not-an-email", "Host": "", "Port": 0 } ]
        }
        """);

        Assert.Throws<JsonException>(() => SettingsService.ReadImport(badImapPath));
    }

    [Fact]
    public void ImapMailServiceConfigureToleratesNullAndNullElements()
    {
        var store = new MailCredentialStore(Path.Combine(_dir, "mail.dat"), new PlainProtector());
        var service = new ImapMailService(new NullSessionFactory(), store);
        service.Configure(null);
        Assert.False(service.IsAvailable);

        service.Configure(new ImapAccount[] { null!, new ImapAccount { Address = "", Host = "imap.gmail.com", Port = 993 } });
        Assert.False(service.IsAvailable);
    }

    [Fact]
    public void MailCredentialStoreRemoveOrErrorReportsLockedFileFailure()
    {
        Directory.CreateDirectory(_dir);
        string path = Path.Combine(_dir, "locked-mail.dat");
        var store = new MailCredentialStore(path, new PlainProtector());
        store.Save("me@gmail.com", "secret");

        using var lockStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
        string? err = store.RemoveOrError("me@gmail.com");
        Assert.NotNull(err);
        Assert.NotEmpty(err);
    }

    [Fact]
    public async Task CalendarDisconnectDeletesBackupAndCorruptCacheFiles()
    {
        Directory.CreateDirectory(_dir);
        using var http = new HttpClient(new EmptyHttpHandler());
        using var service = new CalendarFeedService(new PlainProtector(), http, _dir);

        string cacheDir = Path.Combine(_dir, "Calendar");
        Directory.CreateDirectory(cacheDir);
        string cachePath = Path.Combine(cacheDir, "events.json");
        File.WriteAllText(cachePath, "{}");
        File.WriteAllText(cachePath + ".bak", "{}");
        File.WriteAllText(cachePath + ".corrupt-123", "{}");

        string err = service.Disconnect();
        Assert.Equal("", err);
        Assert.False(File.Exists(cachePath));
        Assert.False(File.Exists(cachePath + ".bak"));
        Assert.False(File.Exists(cachePath + ".corrupt-123"));
        await Task.CompletedTask;
    }
}
