using System.Runtime.CompilerServices;

namespace MochiDock.Services;

/// <summary>
/// Runs the body of an asynchronous WPF event handler (a click or key press) so that a failure is logged instead of reaching
/// <c>App.DispatcherUnhandledException</c>, which records a crash and ends the app. The body runs synchronously up to its first
/// await, so a handler can still set <c>e.Handled</c> in time. Use only for user-initiated UI actions; background work keeps its
/// own ownership, cancellation and error handling.
/// </summary>
internal static class UiAsync
{
    /// <summary>For an event handler: <c>void X_Click(object s, RoutedEventArgs e) => UiAsync.Fire(async () => { ... }, "Media");</c></summary>
    public static async void Fire(Func<Task> work, string area, [CallerMemberName] string? handler = null) =>
        await RunAsync(work, area, handler).ConfigureAwait(true);

    /// <summary>Awaits <paramref name="work"/>; never throws. Cancellation is silent, any other failure is logged under <paramref name="area"/>.</summary>
    internal static async Task RunAsync(Func<Task> work, string area, string? handler = null)
    {
        try { await work().ConfigureAwait(true); }
        catch (OperationCanceledException) { }
        catch (Exception ex) { AppLog.Error(area, ex, handler); }
    }
}
