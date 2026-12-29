using System.Text.Json;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;

/// <summary>A settings file never holds a password, but it names the servers: an import must not send a saved password to a new one.</summary>
[Collection(MochiDock.Tests.TestCollections.SettingsFile)]
public class SavedLoginPolicyTests
{
    static ImapAccount Mail(string address, string host, int port = 993) => new() { Address = address, Host = host, Port = port };

    [Fact]
    public void AMailAccountKeepsItsPasswordOnlyOnTheSameServer()
    {
        ImapAccount?[] current = [Mail("me@a.com", "imap.a.com"), Mail("you@b.com", "imap.b.com"), null];
        Assert.Empty(SavedLoginPolicy.MovedMailAccounts(current, [Mail("ME@a.com ", " IMAP.a.com")]));
        Assert.Equal(["me@a.com"], SavedLoginPolicy.MovedMailAccounts(current, [Mail("me@a.com", "imap.evil.com"), Mail("you@b.com", "imap.b.com")]));
        Assert.Equal(["me@a.com"], SavedLoginPolicy.MovedMailAccounts(current, [Mail("me@a.com", "imap.a.com", 1993)]));
        Assert.Equal(["me@a.com"], SavedLoginPolicy.MovedMailAccounts(current, [Mail("me@a.com", "imap.b.com")]));                                    // another account's server
        Assert.Equal(["me@a.com"], SavedLoginPolicy.MovedMailAccounts(current, [Mail("me@a.com", "imap.a.com"), Mail("me@a.com", "imap.evil.com")])); // listed twice
        Assert.Equal(["new@c.com"], SavedLoginPolicy.MovedMailAccounts(current, [Mail("new@c.com", "imap.c.com")]));
    }

    [Theory]
    [InlineData("http://192.168.1.5:3000", "http://192.168.1.5:3000/", false)]
    [InlineData("http://NAS:3000", "nas:3000", false)]
    [InlineData("http://nas:3000", "", false)]                      // no server: nothing is sent
    [InlineData("http://nas:3000", "http://nas:3001", true)]
    [InlineData("https://nas:3000", "http://nas:3000", true)]       // the password would travel in the clear
    [InlineData("http://nas:3000", "http://nas.evil.com:3000", true)]
    [InlineData("http://nas:3000", "http://nas:3000@evil.com", true)]
    [InlineData("", "http://nas:3000", true)]
    [InlineData(null, "http://nas:3000", true)]
    public void AnotherWhatsAppServerIsNoticed(string? current, string next, bool moved) => Assert.Equal(moved, SavedLoginPolicy.ServerMoved(current, next));

    static string File(string mailHost, string server)
    {
        string path = Path.Combine(TestDataIsolation.Root, "import-" + Guid.NewGuid().ToString("N") + ".json");
        System.IO.File.WriteAllText(path, JsonSerializer.Serialize(new { RemoteGowaUrl = server, ImapAccounts = new[] { Mail("me@a.com", mailHost), Mail("you@b.com", "imap.b.com") } }));
        return path;
    }

    [Fact]
    public void AnImportThatChangesAServerForgetsItsPassword()
    {
        Directory.CreateDirectory(TestDataIsolation.Root);
        var mail = MailCredentialStore.Default;
        try
        {
            SettingsService.CommitImport(new AppSettings { RemoteGowaUrl = "http://nas:3000", ImapAccounts = { Mail("me@a.com", "imap.a.com"), Mail("you@b.com", "imap.b.com") } });
            mail.Save("me@a.com", "mine");
            mail.Save("you@b.com", "yours");
            GowaCredentialStore.Save("user", "server password");

            // The same servers: nothing is asked again.
            Assert.Empty(SettingsService.CommitImport(SettingsService.ReadImport(File("imap.a.com", "http://nas:3000"))));
            Assert.Equal("mine", mail.Load("me@a.com"));
            Assert.NotNull(GowaCredentialStore.Load());

            // Reading a file changes nothing yet: it can still be refused.
            var import = SettingsService.ReadImport(File("imap.evil.com", "http://evil.example:3000"));
            Assert.Equal("mine", mail.Load("me@a.com"));

            Assert.Equal(["me@a.com", "the WhatsApp server"], SettingsService.CommitImport(import));
            Assert.Null(mail.Load("me@a.com"));
            Assert.Null(GowaCredentialStore.Load());
            Assert.Equal("yours", mail.Load("you@b.com"));
            Assert.Equal("http://evil.example:3000", SettingsService.Load().RemoteGowaUrl);

            // Nothing was saved for these servers any more, so there is nothing to ask for.
            Assert.Empty(SettingsService.CommitImport(SettingsService.ReadImport(File("imap.other.com", "http://other.example:3000"))));
        }
        finally
        {
            mail.Remove("me@a.com");
            mail.Remove("you@b.com");
            GowaCredentialStore.Clear();
            SettingsService.CommitImport(new AppSettings());
        }
    }
}
