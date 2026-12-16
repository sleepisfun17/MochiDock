using System.IO;
using System.Runtime.CompilerServices;
using MochiDock.Services;

/// <summary>
/// Runs before any test: every default data path (settings, log, caches, sealed credentials) goes to a scratch folder, so no app test
/// can read or overwrite the real %AppData%\MochiDock or %LocalAppData%\MochiDock of the person running the tests.
/// </summary>
internal static class TestDataIsolation
{
    public static readonly string Root = Path.Combine(Path.GetTempPath(), "MochiDock.AppTests", Guid.NewGuid().ToString("N"));

    [ModuleInitializer]
    internal static void Redirect() => AppDataPaths.RedirectForTests(Root);
}

public class TestDataIsolationTests
{
    [Fact]
    public void DataAndLogLiveInTheScratchFolder()
    {
        Assert.True(AppDataPaths.IsRedirected);
        Assert.StartsWith(TestDataIsolation.Root, AppDataPaths.Local, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith(TestDataIsolation.Root, AppDataPaths.Roaming, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith(TestDataIsolation.Root, AppLog.Directory, StringComparison.OrdinalIgnoreCase);
    }
}
