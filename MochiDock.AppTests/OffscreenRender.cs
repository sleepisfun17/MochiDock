using System.Runtime.CompilerServices;

namespace MochiDock.AppTests;

/// <summary>
/// Lets WPF animate and draw without a display. Otherwise every picture comes out empty while the PC's Remote Desktop session is
/// disconnected, and the tests that look at pictures fail.
/// </summary>
internal static class OffscreenRender
{
    [ModuleInitializer]
    internal static void On()
    {
        AppContext.SetSwitch("Switch.System.Windows.Media.ShouldRenderEvenWhenNoDisplayDevicesAreAvailable", true);
        System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
    }
}
