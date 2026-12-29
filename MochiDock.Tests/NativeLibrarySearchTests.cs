using System.Runtime.InteropServices;
using MochiDock.Services;

public class NativeLibrarySearchTests
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr LoadLibraryW(string name);

    static string Folder(string dllName)
    {
        string folder = Path.Combine(TestDataIsolation.Root, "dll-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        File.Copy(Path.Combine(Environment.SystemDirectory, "version.dll"), Path.Combine(folder, dllName));   // any small DLL under a name nothing else has
        return folder;
    }

    [Fact]
    public void ADllPlantedOnPathIsNotLoaded()
    {
        string control = "mochidock-control-" + Guid.NewGuid().ToString("N") + ".dll";
        string planted = "mochidock-planted-" + Guid.NewGuid().ToString("N") + ".dll";
        string folder = Folder(planted);
        File.Copy(Path.Combine(folder, planted), Path.Combine(folder, control));
        string? path = Environment.GetEnvironmentVariable("PATH");
        Environment.SetEnvironmentVariable("PATH", path + ";" + folder);
        try
        {
            Assert.NotEqual(IntPtr.Zero, LoadLibraryW(control));   // what Windows does without the limit

            // The limit holds for the whole test process from here on; nothing in these tests needs a DLL from PATH.
            Assert.True(NativeLibrarySearch.Restrict());
            Assert.Equal(IntPtr.Zero, LoadLibraryW(planted));
            Assert.False(NativeLibrarySearch.LoadFirst([planted]));                              // a bare name is never searched for
            Assert.NotEqual(IntPtr.Zero, LoadLibraryW("version.dll"));                           // System32 still works
            Assert.True(NativeLibrarySearch.LoadFirst([Path.Combine(folder, "none.dll"), Path.Combine(folder, planted)]));
            Assert.NotEqual(IntPtr.Zero, LoadLibraryW(planted));                                 // loaded by its full path, its name now finds that copy
        }
        finally { Environment.SetEnvironmentVariable("PATH", path); }
    }

    [Fact]
    public void WithoutTheDriverNothingIsLoaded() =>
        Assert.False(NativeLibrarySearch.LoadFirst([Path.Combine(TestDataIsolation.Root, "nowhere", "nvml.dll")]));

    [Fact]
    public void TheAppLimitsTheSearchBeforeAnythingElseAndGuardsNvml()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "AGENTS.md"))) root = root.Parent;
        string app = File.ReadAllText(Path.Combine(root!.FullName, "MochiDock", "App.xaml.cs"));
        int restrict = app.IndexOf("NativeLibrarySearch.Restrict()", StringComparison.Ordinal);
        Assert.InRange(restrict, app.IndexOf("void OnStartup(", StringComparison.Ordinal), app.IndexOf("HandleCliArgs(", StringComparison.Ordinal));
        string hardware = File.ReadAllText(Path.Combine(root.FullName, "MochiDock", "Services", "HardwareMonitorService.cs"));
        Assert.Contains("NativeLibrarySearch.LoadFirst(NvmlPaths()) && nvmlInit() == 0", hardware);
        Assert.Equal(2, hardware.Split("nvmlInit()").Length - 1);   // the import and that one guarded call
    }
}
