using System.Runtime.InteropServices;
using System.Windows;

namespace MochiDock.Services;

/// <summary>
/// Starts every drag that begins in MochiDock. Windows can refuse one, for example with "A drag operation is already in progress", and
/// that must not close the app.
/// </summary>
internal static class SafeDrag
{
    /// <summary>What the drop did, or null when Windows refused the drag.</summary>
    public static DragDropEffects? Start(DependencyObject source, object data, DragDropEffects allowed) =>
        Run(() => DragDrop.DoDragDrop(source, data, allowed));

    internal static DragDropEffects? Run(Func<DragDropEffects> drag)
    {
        try { return drag(); }
        catch (Exception ex) when (ex is COMException or InvalidOperationException) { AppLog.Warn("Drag", ex); return null; }
    }
}
