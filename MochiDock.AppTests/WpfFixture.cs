using System.Windows;
using System.Windows.Threading;

namespace MochiDock.AppTests;

/// <summary>
/// One STA thread with a running dispatcher and a WPF <see cref="Application"/> for the whole test run: WPF objects must be
/// created and used on an STA thread, and only one Application may exist per process. The app's own <c>App</c> class is not
/// started (it registers the single-instance mutex and services); tests add the resources they need.
/// </summary>
public sealed class WpfFixture : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly Thread _thread;

    public WpfFixture()
    {
        using var ready = new ManualResetEventSlim();
        Dispatcher? dispatcher = null;
        _thread = new Thread(() =>
        {
            dispatcher = Dispatcher.CurrentDispatcher;
            _ = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            ready.Set();
            Dispatcher.Run();
        }) { IsBackground = true, Name = "WPF test thread" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        ready.Wait();
        _dispatcher = dispatcher!;
    }

    /// <summary>Runs <paramref name="action"/> on the WPF thread; an exception is rethrown to the test.</summary>
    public void Run(Action action) => _dispatcher.Invoke(action);

    public T Run<T>(Func<T> func) => _dispatcher.Invoke(func);

    public void Dispose() => _dispatcher.InvokeShutdown();
}

/// <summary>Tests in this collection share <see cref="WpfFixture"/> and never run in parallel with each other.</summary>
[CollectionDefinition(Name)]
public sealed class WpfCollection : ICollectionFixture<WpfFixture>
{
    public const string Name = "WPF";
}
