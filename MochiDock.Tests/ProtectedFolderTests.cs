using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using MochiDock.Services;

[SupportedOSPlatform("windows")]
public class ProtectedFolderTests : IDisposable
{
    readonly string _root = Path.Combine(TestDataIsolation.Root, "protected-" + Guid.NewGuid().ToString("N"));
    public ProtectedFolderTests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    // Without the owner, which only an Administrator may set to someone else; the tests also run without those rights.
    static string AccessRules => ProtectedFolder.AdministratorsOnly["O:BA".Length..];

    [Fact]
    public void OnlyAdministratorsAndSystemGetAccessFromTheFirstMoment()
    {
        Assert.StartsWith("O:BAD:P(", ProtectedFolder.AdministratorsOnly);
        string path = Path.Combine(_root, "new");
        ProtectedFolder.CreateNew(path, AccessRules);

        var security = new DirectoryInfo(path).GetAccessControl(AccessControlSections.Access);
        Assert.True(security.AreAccessRulesProtected);   // nothing is inherited from %ProgramData%, where every user may write
        var sids = security.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().Select(r => (SecurityIdentifier)r.IdentityReference).ToList();
        Assert.Equal(2, sids.Count);
        Assert.Contains(sids, s => s.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid));
        Assert.Contains(sids, s => s.IsWellKnown(WellKnownSidType.LocalSystemSid));
    }

    /// <summary>
    /// The folder exactly as an update makes it. Only an Administrator may give a folder to Administrators, so this runs on the
    /// build server, before a release is published; on a normal desktop it has nothing to check.
    /// </summary>
    [Fact]
    public void AnAdministratorCanMakeUseAndDeleteTheUpdateFolder()
    {
        if (!Environment.IsPrivilegedProcess)
        {
            Assert.NotEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));   // never skipped there
            return;
        }
        string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "MochiDock-Test-" + Guid.NewGuid().ToString("N"));
        ProtectedFolder.CreateNew(path);
        try
        {
            Assert.True(ProtectedFolder.IsAdministratorOwned(path));
            string program = Path.Combine(path, "setup.exe");
            File.WriteAllBytes(program, File.ReadAllBytes(Path.Combine(Environment.SystemDirectory, "hostname.exe")));
            using var held = new FileStream(program, FileMode.Open, FileAccess.Read, FileShare.Read);   // as UpdateInstaller.Launch holds it
            using var started = Process.Start(new ProcessStartInfo(program) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = path })!;
            Assert.True(started.WaitForExit(10_000));
            Assert.Equal(0, started.ExitCode);
        }
        finally { Directory.Delete(path, recursive: true); }
        Assert.False(Directory.Exists(path));
    }

    [Fact]
    public void AFolderThatAlreadyExistsIsNeverTakenOver()
    {
        string path = Path.Combine(_root, "planted");
        Directory.CreateDirectory(path);
        Assert.ThrowsAny<Exception>(() => ProtectedFolder.CreateNew(path, AccessRules));
    }

    [Fact]
    public void OnlyARealFolderOfAdministratorsOrSystemIsTrusted()
    {
        string programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        Assert.True(ProtectedFolder.IsAdministratorOwned(programData));                    // SYSTEM's
        Assert.False(ProtectedFolder.IsAdministratorOwned(Environment.SystemDirectory));   // TrustedInstaller's
        Assert.False(ProtectedFolder.IsAdministratorOwned(Path.Combine(_root, "missing")));

        string junction = Path.Combine(_root, "junction");
        using (var mklink = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{junction}\" \"{programData}\"") { CreateNoWindow = true, UseShellExecute = false })!)
            mklink.WaitForExit();
        Assert.True(Directory.Exists(junction));
        Assert.False(ProtectedFolder.IsAdministratorOwned(junction));                      // a link to a trusted folder is not one
        Directory.Delete(junction);
    }
}
