using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using MochiDock.Core;

namespace MochiDock.Services;

/// <summary>
/// Keeps one saved Riot sign-in per game and swaps it into the Riot Client before starting that game. A sign-in is a copy of the
/// client's private settings file, sealed for this Windows user (DPAPI) in riot-accounts.dat; it is never put in settings.json,
/// exports or logs. Every method returns a message for the user; "" means done.
/// </summary>
public sealed class RiotAccountService
{
    private sealed record Saved(string Subject, byte[] Session, DateTime SavedAt);

    private readonly DpapiProtector _protector = new();
    private readonly SemaphoreSlim _gate = new(1, 1);

    public static RiotAccountService Instance { get; } = new();

    private static string StorePath => Path.Combine(AppDataPaths.Local, "riot-accounts.dat");

    private static string SessionPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Riot Games", "Riot Client", "Data", "RiotGamesPrivateSettings.yaml");

    public DateTime? SavedAt(RiotGame game) => Load().TryGetValue(game, out var saved) ? saved.SavedAt : null;

    /// <summary>Saves the account the Riot Client is signed in to now for this game.</summary>
    public string SaveCurrent(RiotGame game)
    {
        try
        {
            if (!File.Exists(SessionPath)) return "The Riot Client's sign-in file was not found. Sign in once, then try again.";
            var bytes = File.ReadAllBytes(SessionPath);
            var info = RiotSessionPolicy.Read(Encoding.UTF8.GetString(bytes));
            if (!info.IsSignedIn) return "No saved sign-in found. Sign in to the Riot Client with \"Stay signed in\" ticked, then try again.";
            var store = Load();
            store[game] = new Saved(info.Subject!, bytes, DateTime.Now);
            Save(store);
            return "";
        }
        catch (Exception ex) { AppLog.Warn("Riot", ex); return "Could not save the sign-in: " + ex.Message; }
    }

    public string Forget(RiotGame game)
    {
        try
        {
            var store = Load();
            if (store.Remove(game)) Save(store);
            return "";
        }
        catch (Exception ex) { AppLog.Warn("Riot", ex); return "Could not remove the sign-in: " + ex.Message; }
    }

    /// <summary>
    /// Sets the signed-in account aside and opens the Riot Client at its login screen, so a second account can be signed in.
    /// The account set aside must already be saved.
    /// </summary>
    public Task<string> AddAnotherAsync() => RunAsync(AddAnother, "Could not open the Riot Client");

    /// <summary>Signs the Riot Client in to this game's saved account and starts the game.</summary>
    public Task<string> LaunchAsync(RiotGame game) => RunAsync(() => Launch(game), "Could not start the game");

    private async Task<string> RunAsync(Func<string> action, string failure)
    {
        if (!await _gate.WaitAsync(0)) return "A Riot launch is already in progress.";
        try { return await Task.Run(action); }
        catch (Exception ex) { AppLog.Warn("Riot", ex); return failure + ": " + ex.Message; }
        finally { _gate.Release(); }
    }

    private string AddAnother()
    {
        var client = FindClient();
        if (client == null) return "The Riot Client was not found on this PC.";
        var store = Load();
        var current = ReadCurrent();
        if (current.IsSignedIn && !store.Values.Any(s => s.Subject == current.Subject)) return Unsaved;
        if (RiotSessionPolicy.GameProcesses.Any(IsRunning)) return "Close the running Riot game first.";
        if (!CloseClient()) return "The Riot Client would not close. Close it, then try again.";

        if (File.Exists(SessionPath))
        {
            if (!KeepCurrent(store)) return Unsaved;
            DpapiProtector.WriteAtomicBytes(SessionPath, Encoding.UTF8.GetBytes(RiotSessionPolicy.SignedOut(File.ReadAllText(SessionPath))));
        }
        Start(client, "");
        return "";
    }

    // The client may have renewed its session up to the moment it closed: keep the newest copy of the account it had. False when
    // that account is not saved anywhere, so it must not be overwritten.
    private bool KeepCurrent(Dictionary<RiotGame, Saved> store)
    {
        var now = ReadCurrent();
        if (!now.IsSignedIn) return true;
        if (!store.Values.Any(s => s.Subject == now.Subject)) return false;
        var bytes = File.ReadAllBytes(SessionPath);
        foreach (var (slot, saved) in store.ToList())
            if (saved.Subject == now.Subject) store[slot] = saved with { Session = bytes, SavedAt = DateTime.Now };
        Save(store);
        return true;
    }

    private string Launch(RiotGame game)
    {
        var client = FindClient();
        if (client == null) return "The Riot Client was not found on this PC.";
        var store = Load();
        if (!store.TryGetValue(game, out var target)) return "No sign-in is saved for this game yet.";

        var subjects = store.Values.Select(s => s.Subject).ToList();
        var action = RiotSessionPolicy.Decide(ReadCurrent(), target.Subject, subjects);
        if (action == RiotSwitchAction.RefuseUnsaved) return Unsaved;
        if (action == RiotSwitchAction.Swap)
        {
            if (RiotSessionPolicy.GameProcesses.Any(IsRunning)) return "Close the running Riot game first.";
            if (!CloseClient()) return "The Riot Client would not close. Close it, then try again.";

            if (!KeepCurrent(store)) return Unsaved;
            if (ReadCurrent().Subject != target.Subject) DpapiProtector.WriteAtomicBytes(SessionPath, target.Session);
        }
        Start(client, RiotSessionPolicy.LaunchArguments(game));
        return action == RiotSwitchAction.Swap && WasRejected(target.Session) ? Expired : "";
    }

    private const string Expired = "Riot no longer accepts that saved sign-in (signing out in the Riot Client cancels it). Sign in by hand with \"Stay signed in\" ticked, then save it again.";

    // The client renews the session when it starts, rewriting the file: signed in means accepted, signed out means refused.
    // Silence within the wait is not reported as a failure.
    private static bool WasRejected(byte[] written)
    {
        for (int i = 0; i < 45; i++)
        {
            Thread.Sleep(1000);
            try
            {
                if (!File.Exists(SessionPath)) continue;
                var bytes = File.ReadAllBytes(SessionPath);
                if (bytes.AsSpan().SequenceEqual(written)) continue;
                return !RiotSessionPolicy.Read(Encoding.UTF8.GetString(bytes)).IsSignedIn;
            }
            catch (IOException) { /* the client is writing it */ }
        }
        return false;
    }

    private const string Unsaved = "The Riot Client is signed in to an account that is not saved here. Save it for a game first (or sign out), so its sign-in is not lost.";

    private static RiotSessionInfo ReadCurrent() =>
        RiotSessionPolicy.Read(File.Exists(SessionPath) ? File.ReadAllText(SessionPath) : null);

    private static bool IsRunning(string name)
    {
        var found = Process.GetProcessesByName(name);
        foreach (var p in found) p.Dispose();
        return found.Length > 0;
    }

    private static bool CloseClient()
    {
        foreach (var name in RiotSessionPolicy.ClientProcesses)
            foreach (var process in Process.GetProcessesByName(name))
                using (process)
                {
                    try
                    {
                        if (process.CloseMainWindow() && process.WaitForExit(3000)) continue;
                        process.Kill();
                        process.WaitForExit(5000);
                    }
                    catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { AppLog.Warn("Riot", ex); }
                }
        return !RiotSessionPolicy.ClientProcesses.Any(IsRunning);
    }

    private static string? FindClient()
    {
        var installs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Riot Games", "RiotClientInstalls.json");
        if (!File.Exists(installs)) return null;
        using var doc = JsonDocument.Parse(File.ReadAllText(installs));
        foreach (var key in new[] { "rc_default", "rc_live" })
            if (doc.RootElement.TryGetProperty(key, out var value) && value.GetString() is { } path)
            {
                var full = Path.GetFullPath(path);
                if (Path.GetFileName(full).Equals("RiotClientServices.exe", StringComparison.OrdinalIgnoreCase) && File.Exists(full)) return full;
            }
        return null;
    }

    // MochiDock runs elevated; the client must not inherit that.
    private static void Start(string exe, string arguments)
    {
        if (DeElevatedProcessLauncher.IsElevated()) { using var _ = DeElevatedProcessLauncher.LaunchDeElevated(exe, arguments); }
        else { using var _ = Process.Start(new ProcessStartInfo(exe, arguments) { UseShellExecute = false }); }
    }

    private Dictionary<RiotGame, Saved> Load()
    {
        try
        {
            if (!File.Exists(StorePath)) return new();
            var plain = _protector.Unprotect(File.ReadAllBytes(StorePath));
            return JsonSerializer.Deserialize<Dictionary<RiotGame, Saved>>(plain) ?? new();
        }
        catch (Exception ex) { AppLog.Warn("Riot", ex); return new(); }
    }

    private void Save(Dictionary<RiotGame, Saved> store) =>
        DpapiProtector.WriteAtomicBytes(StorePath, _protector.Protect(JsonSerializer.SerializeToUtf8Bytes(store)));
}
