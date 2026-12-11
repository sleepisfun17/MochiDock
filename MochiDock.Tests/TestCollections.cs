namespace MochiDock.Tests;

/// <summary>
/// Test classes in one xunit collection run one after another; different collections still run in parallel. Each collection
/// here guards one piece of process-wide state that a static service keeps, so tests that touch it never overlap.
/// </summary>
internal static class TestCollections
{
    /// <summary>
    /// The one settings.json that the static <see cref="MochiDock.Services.SettingsService"/> reads and writes (under the scratch
    /// folder of <see cref="TestDataIsolation"/>), together with its queued writer. Any class that saves, loads, flushes or imports
    /// through SettingsService belongs here: ReadImport reads the live file, and a parallel test that rewrites it at the same moment
    /// failed with "settings.json ... is being used by another process".
    /// </summary>
    public const string SettingsFile = "SettingsFile";
}

[CollectionDefinition(TestCollections.SettingsFile)]
public sealed class SettingsFileCollection;
