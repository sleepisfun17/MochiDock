using System.Runtime.CompilerServices;

namespace MochiDock.AppTests;

/// <summary>Lets WPF animate and draw without a display while the promo video is filmed. The tests themselves run without it.</summary>
internal static class OffscreenRender
{
    [ModuleInitializer]
    internal static void On()
    {
        if (Environment.GetEnvironmentVariable("MOCHIDOCK_FILM") is not { Length: > 0 }) return;
        AppContext.SetSwitch("Switch.System.Windows.Media.ShouldRenderEvenWhenNoDisplayDevicesAreAvailable", true);
        System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
    }
}
