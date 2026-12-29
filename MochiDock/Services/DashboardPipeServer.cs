using System.Collections.Concurrent;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading.Channels;
using MochiDock.Core;

namespace MochiDock.Services;

/// <summary>
/// The local named pipe for dashboard clients (WigiDash, Stream Deck, Rainmeter, a script): \\.\pipe\MochiDock.Dashboard.
/// Transport only, no WPF: the owner publishes state lines and handles commands (see <see cref="DashboardBridge"/>).
///
/// Never blocks the caller: <see cref="Publish"/> only swaps a per-client "latest state" slot, so a slow client skips stale states
/// instead of queueing them, and a client that does not read for <see cref="WriteTimeout"/> is dropped. Up to four clients at a time;
/// each disconnect frees its slot for the next connection, so a dashboard that restarts simply reconnects.
/// Only the current Windows user can open the pipe (also from a non-elevated process); network logons are denied.
/// </summary>
public sealed class DashboardPipeServer : IDisposable
{
    public static readonly TimeSpan WriteTimeout = TimeSpan.FromSeconds(5);
    static readonly TimeSpan SnapshotTimeout = TimeSpan.FromSeconds(2);
    static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    readonly string _pipeName;
    readonly int _maxClients;
    readonly SemaphoreSlim _slots;
    readonly ConcurrentDictionary<int, Client> _clients = new();
    readonly CancellationTokenSource _cts = new();
    Task? _acceptLoop;
    DashboardLine? _latest;
    int _nextClientId, _disposed;

    public DashboardPipeServer(string? pipeName = null, int maxClients = 4)
    {
        _pipeName = string.IsNullOrWhiteSpace(pipeName) ? DashboardProtocol.PipeName : pipeName;
        _maxClients = Math.Clamp(maxClients, 1, 16);
        _slots = new SemaphoreSlim(_maxClients, _maxClients);
    }

    /// <summary>Builds the state sent first to a new client. Null or a failure falls back to the last published state.</summary>
    public Func<CancellationToken, Task<DashboardLine?>>? SnapshotOnConnect { get; init; }

    /// <summary>Runs one parsed command (all but "art_once", which only concerns the connection); returns null on success or an error text for the ack. Called on a pipe thread.</summary>
    public Func<DashboardCommand, Task<string?>>? CommandHandler { get; init; }

    /// <summary>Raised on a pipe thread whenever a client connects or leaves, with the new count.</summary>
    public event Action<int>? ClientCountChanged;

    public int ClientCount => _clients.Count;

    public void Start()
    {
        if (Volatile.Read(ref _disposed) != 0 || _acceptLoop != null) return;
        _acceptLoop = Task.Run(() => AcceptLoopAsync(_cts.Token));
    }

    /// <summary>Hands one JSON line (no newline) to every connected client; only the newest unsent state is kept per client.</summary>
    public void Publish(string line) { if (!string.IsNullOrEmpty(line)) Publish(new DashboardLine(line)); }

    /// <inheritdoc cref="Publish(string)"/>
    public void Publish(DashboardLine line)
    {
        if (Volatile.Read(ref _disposed) != 0) return;
        Volatile.Write(ref _latest, line);
        foreach (var client in _clients.Values) client.OfferState(line);
    }

    async Task AcceptLoopAsync(CancellationToken ct)
    {
        var retry = TimeSpan.FromSeconds(1);
        while (!ct.IsCancellationRequested)
        {
            try { await _slots.WaitAsync(ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { break; }

            NamedPipeServerStream? pipe = null;
            bool handedOff = false;
            try
            {
                pipe = CreateServer(_pipeName, _maxClients);
                await pipe.WaitForConnectionAsync(ct).ConfigureAwait(false);
                var client = new Client(Interlocked.Increment(ref _nextClientId), pipe, ct);
                handedOff = true;
                pipe = null;
                _ = RunClientAsync(client);
                retry = TimeSpan.FromSeconds(1);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                // Typically another process already owns the pipe name, or the pipe broke during the handshake.
                AppLog.Warn("Dashboard", $"Pipe accept failed: {ex.GetType().Name}: {ex.Message}");
                try { await Task.Delay(retry, ct).ConfigureAwait(false); } catch (OperationCanceledException) { break; }
                retry = TimeSpan.FromSeconds(Math.Min(retry.TotalSeconds * 2, 30));
            }
            finally
            {
                pipe?.Dispose();
                if (!handedOff) ReleaseSlot();
            }
        }
    }

    async Task RunClientAsync(Client client)
    {
        _clients[client.Id] = client;
        RaiseCount();
        try
        {
            // The immediate snapshot: fresh from the owner when possible, else the last state sent to anyone.
            DashboardLine? snapshot = null;
            if (SnapshotOnConnect is { } build)
            {
                try
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(client.Token);
                    timeout.CancelAfter(SnapshotTimeout);
                    snapshot = await build(timeout.Token).WaitAsync(timeout.Token).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !client.Token.IsCancellationRequested)
                {
                    AppLog.Warn("Dashboard", $"Snapshot for a new client failed: {ex.GetType().Name}");
                }
            }
            snapshot ??= Volatile.Read(ref _latest);
            if (snapshot != null) client.OfferState(snapshot);

            var writer = WriteLoopAsync(client);
            var reader = ReadLoopAsync(client);
            await Task.WhenAny(writer, reader).ConfigureAwait(false);
            client.Cancel();
            await Task.WhenAll(Quiet(writer), Quiet(reader)).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { AppLog.Warn("Dashboard", $"Client {client.Id} failed: {ex.GetType().Name}: {ex.Message}"); }
        finally
        {
            _clients.TryRemove(client.Id, out _);
            client.Dispose();
            ReleaseSlot();
            RaiseCount();
        }
    }

    static async Task Quiet(Task task) { try { await task.ConfigureAwait(false); } catch { /* the client is going away */ } }

    static async Task WriteLoopAsync(Client client)
    {
        var ct = client.Token;
        while (await client.Signal.Reader.WaitToReadAsync(ct).ConfigureAwait(false))
        {
            while (client.Signal.Reader.TryRead(out _)) { }
            while (client.Acks.Reader.TryRead(out var ack)) await WriteLineAsync(client, ack, ct).ConfigureAwait(false);
            if (client.TakeState() is { } state)
            {
                await WriteLineAsync(client, state.For(client.ArtOnce, client.SentArtId), ct).ConfigureAwait(false);
                client.SentArtId = state.ArtId;
            }
        }
    }

    static async Task WriteLineAsync(Client client, string line, CancellationToken ct)
    {
        byte[] bytes = Utf8.GetBytes(line + "\n");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(WriteTimeout);   // a client that stopped reading is dropped, so it can reconnect cleanly
        await client.Pipe.WriteAsync(bytes, timeout.Token).ConfigureAwait(false);
        await client.Pipe.FlushAsync(timeout.Token).ConfigureAwait(false);
    }

    async Task ReadLoopAsync(Client client)
    {
        var ct = client.Token;
        var buffer = new byte[1024];
        var pending = new List<byte>(256);
        while (!ct.IsCancellationRequested)
        {
            int read = await client.Pipe.ReadAsync(buffer, ct).ConfigureAwait(false);
            if (read == 0) return;   // the client closed its end
            for (int i = 0; i < read; i++)
            {
                byte b = buffer[i];
                if (b != (byte)'\n')
                {
                    pending.Add(b);
                    if (pending.Count > DashboardProtocol.MaxCommandLineBytes) { AppLog.Warn("Dashboard", $"Client {client.Id} sent an over-long line; disconnecting."); return; }
                    continue;
                }
                string line = Utf8.GetString(pending.ToArray()).TrimEnd('\r');
                pending.Clear();
                if (line.Trim().Length == 0) continue;
                await HandleLineAsync(client, line).ConfigureAwait(false);
            }
        }
    }

    async Task HandleLineAsync(Client client, string line)
    {
        string name = DashboardProtocol.CommandName(line);
        if (!DashboardProtocol.TryParseCommand(line, out var command, out var error) || command == null)
        {
            client.OfferAck(DashboardProtocol.Ack(name, ok: false, error));
            return;
        }
        if (command.Kind == DashboardCommandKind.ArtOnce)
        {
            client.ArtOnce = true;
            client.OfferAck(DashboardProtocol.Ack(name, ok: true));
            return;
        }
        string? failure = null;
        try { failure = CommandHandler == null ? "no handler" : await CommandHandler(command).ConfigureAwait(false); }
        catch (Exception ex) { failure = "command failed"; AppLog.Warn("Dashboard", $"Command {name} failed: {ex.GetType().Name}: {ex.Message}"); }
        client.OfferAck(DashboardProtocol.Ack(name, ok: failure == null, failure));
    }

    void ReleaseSlot() { try { _slots.Release(); } catch (ObjectDisposedException) { } catch (SemaphoreFullException) { } }

    void RaiseCount()
    {
        if (Volatile.Read(ref _disposed) != 0) return;
        try { ClientCountChanged?.Invoke(_clients.Count); }
        catch (Exception ex) { AppLog.Warn("Dashboard", ex); }
    }

    /// <summary>A pipe only this Windows user can open (the elevated dock and a normal-rights dashboard share the user SID); no network logons.</summary>
    static NamedPipeServerStream CreateServer(string name, int maxClients)
    {
        if (OperatingSystem.IsWindows())
        {
            var security = new PipeSecurity();
            var user = WindowsIdentity.GetCurrent().User ?? throw new InvalidOperationException("No current user SID.");
            security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
            security.AddAccessRule(new PipeAccessRule(user, PipeAccessRights.FullControl, AccessControlType.Allow));
            return NamedPipeServerStreamAcl.Create(name, PipeDirection.InOut, maxClients, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, security);
        }
        return new NamedPipeServerStream(name, PipeDirection.InOut, maxClients, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
    }

    /// <summary>Stops accepting, disconnects every client and waits up to <paramref name="wait"/> for the loops to end.</summary>
    public void Stop(TimeSpan wait)
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        try { _cts.Cancel(); } catch (ObjectDisposedException) { }
        foreach (var client in _clients.Values) client.Cancel();
        try { _acceptLoop?.Wait(wait); } catch (AggregateException) { }
    }

    public void Dispose() => Stop(TimeSpan.FromSeconds(1));

    sealed class Client : IDisposable
    {
        readonly CancellationTokenSource _cts;
        DashboardLine? _state;
        volatile bool _artOnce;
        public Client(int id, NamedPipeServerStream pipe, CancellationToken serverToken)
        {
            Id = id;
            Pipe = pipe;
            _cts = CancellationTokenSource.CreateLinkedTokenSource(serverToken);
            Token = _cts.Token;
        }
        public int Id { get; }
        public NamedPipeServerStream Pipe { get; }
        public CancellationToken Token { get; }
        /// <summary>The client keeps the album art, so it is sent only when it changes.</summary>
        public bool ArtOnce { get => _artOnce; set => _artOnce = value; }
        /// <summary>The picture in the last state sent ("" without one). Only the write loop uses it.</summary>
        public string SentArtId { get; set; } = "";
        public Channel<string> Acks { get; } = Channel.CreateBounded<string>(new BoundedChannelOptions(32) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });
        public Channel<bool> Signal { get; } = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });
        public void OfferState(DashboardLine line) { Volatile.Write(ref _state, line); Signal.Writer.TryWrite(true); }
        public void OfferAck(string line) { Acks.Writer.TryWrite(line); Signal.Writer.TryWrite(true); }
        public DashboardLine? TakeState() => Interlocked.Exchange(ref _state, null);
        public void Cancel() { try { _cts.Cancel(); } catch (ObjectDisposedException) { } try { Pipe.Dispose(); } catch { /* already closed */ } }
        public void Dispose() { Cancel(); _cts.Dispose(); }
    }
}
