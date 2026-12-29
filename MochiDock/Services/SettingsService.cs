using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using MochiDock.Models;

namespace MochiDock.Services;

public static class SettingsService
{
    private static string SettingsPath => Path.Combine(AppDataPaths.Roaming, "settings.json");
    public static string SettingsFilePath => SettingsPath;
    private static readonly QueuedJsonWriter Writer = new();
    public static event Action<string>? PersistenceError;

    public static AppSettings Load()
    {
        string legacy = Path.Combine(AppContext.BaseDirectory, "settings.json");
        if (!File.Exists(SettingsPath) && File.Exists(legacy))
        {
            var old = AtomicJsonStore.Load(legacy, () => new AppSettings());
            if (old.Status == JsonLoadStatus.Loaded)
                try { AtomicJsonStore.Save(SettingsPath, old.Value); } catch (Exception ex) { PersistenceError?.Invoke(ex.Message); }
        }
        // A fresh install has no Tasks tab to migrate, so Today stays off like the other optional tabs.
        bool fresh = !File.Exists(SettingsPath);
        var result=AtomicJsonStore.Load(SettingsPath, () => new AppSettings { TasksTabMerged = fresh, WhatsAppOptInMigrated = fresh, TaskbarItemsMigrated = fresh, TempThresholdsMigrated = fresh });
        if(result.Status==JsonLoadStatus.Loaded) DailyBackup.Run(SettingsPath, MochiDock.Core.DailyBackupPolicy.Settings);
        var loaded=result.Value;
        Prepare(loaded, strict: false, HasGowaSession());
        // The WhatsApp webhook token is created once and kept, so a shared GOWA server's webhook URL stays valid across restarts.
        // Also persist immediately when recovered from .bak so a subsequent Load() does not see a missing file and reset to defaults.
        bool needsSave = result.Status == JsonLoadStatus.Recovered;
        if (string.IsNullOrWhiteSpace(loaded.RemoteWebhookToken))
        {
            loaded.RemoteWebhookToken = GowaService.NewWebhookToken();
            needsSave = true;
        }
        if (needsSave && result.CanWrite) { Save(loaded); FlushAsync().GetAwaiter().GetResult(); }
        return loaded;
    }

    /// <summary>True when this PC holds local GOWA session data, i.e. a WhatsApp device was linked here before.</summary>
    private static bool HasGowaSession()
    {
        try
        {
            string dir = Path.Combine(AppDataPaths.Local, "GOWA", "storages");
            return Directory.Exists(dir) && Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Any();
        }
        catch { return false; }
    }

    public static void Save(AppSettings settings) =>
        Writer.Enqueue(SettingsPath, settings, msg => PersistenceError?.Invoke(msg));

    public static Task FlushAsync() => Writer.FlushAsync();
    public static Task<bool> SavedAsync() => Writer.SavedAsync();
    /// <summary>
    /// Writes a portable export (<see cref="MochiDock.Core.SettingsTransfer.Format"/>): the saved settings without secrets,
    /// <paramref name="tasks"/>, and this PC's own values in a part that only this PC reads back. Mail and WhatsApp passwords live in DPAPI stores and never leave the PC.
    /// </summary>
    public static void Export(string path, JsonArray tasks)
    {
        FlushAsync().GetAwaiter().GetResult();
        var settings = JsonNode.Parse(File.ReadAllText(SettingsPath)) as JsonObject ?? throw new JsonException("Settings must be an object.");
        var export = MochiDock.Core.SettingsTransfer.BuildExport(settings, tasks, PcId);
        File.WriteAllText(path, export.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>
    /// Recognizes this PC in an export: a one-way code made from Windows' own id for the installation, so the file does not say which
    /// PC wrote it. Empty when it cannot be read; the export then has no part for this PC.
    /// </summary>
    internal static string PcId { get; } = ReadPcId();

    /// <summary>The same kind of code, short, to name this PC's file in a shared folder.</summary>
    internal static string LinkId { get; } = (PcId.Length > 0 ? PcId
        : Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes("MochiDock-link|" + Environment.MachineName))))[..12];

    private static string ReadPcId()
    {
        if (!OperatingSystem.IsWindows()) return "";
        try
        {
            using var key = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64)
                .OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
            return key?.GetValue("MachineGuid") is string { Length: > 0 } id
                ? Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes("MochiDock-export|" + id)))[..32]
                : "";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { AppLog.Warn("Settings", ex); return ""; }
    }

    /// <summary>
    /// A validated import that has not been saved yet. <see cref="Tasks"/> is null for a plain settings.json. <see cref="FromThisPc"/>:
    /// the PC's own values came from the file too. <see cref="HasTaskbar"/>: the file holds the taskbar's items and look.
    /// </summary>
    public sealed record ImportedSettings(AppSettings Settings, JsonArray? Tasks, bool FromThisPc = false, bool HasTaskbar = true)
    {
        /// <summary>Mail addresses the file signs in to another server; their saved passwords must not go there.</summary>
        public IReadOnlyList<string> MovedMailAccounts { get; init; } = [];

        /// <summary>The file names another WhatsApp server than the one the saved login is for.</summary>
        public bool WhatsAppServerMoved { get; init; }
    }

    /// <summary>
    /// Reads an export file or an older plain settings.json, keeps this PC's values for the local-only keys (or takes them from the file when this PC wrote it), then validates
    /// and migrates the result. Nothing is written; call <see cref="CommitImport"/> once everything in the file is accepted.
    /// </summary>
    public static ImportedSettings ReadImport(string path)
    {
        string json = File.ReadAllText(path);
        var (imported, tasks) = MochiDock.Core.SettingsTransfer.Parse(json);
        var thisPc = MochiDock.Core.SettingsTransfer.ReadThisPc(json, PcId);
        bool hasTaskbar = MochiDock.Core.SettingsTransfer.HasTaskbar(imported);
        FlushAsync().GetAwaiter().GetResult();
        var current = ReadCurrentJson();
        MochiDock.Core.SettingsTransfer.Merge(imported, current, thisPc);
        var settings = ReadChecked(imported);
        // The user's own days are joined with the ones here, so an older file (or one without any) loses none.
        settings.MyDays = MochiDock.Core.MyDays.Add(DaysOf(current), settings.MyDays, DateTimeOffset.UtcNow).Days;
        return new ImportedSettings(settings, tasks, thisPc != null, hasTaskbar)
        {
            MovedMailAccounts = MochiDock.Core.SavedLoginPolicy.MovedMailAccounts(MailAccountsOf(current), settings.ImapAccounts),
            WhatsAppServerMoved = MochiDock.Core.SavedLoginPolicy.ServerMoved(
                current?[nameof(AppSettings.RemoteGowaUrl)] is JsonValue value && value.TryGetValue<string>(out var url) ? url : null, settings.RemoteGowaUrl),
        };
    }

    private static List<MochiDock.Core.ImapAccount?> MailAccountsOf(JsonObject? settings)
    {
        try { return settings?[nameof(AppSettings.ImapAccounts)]?.Deserialize<List<MochiDock.Core.ImapAccount?>>() ?? new(); }
        catch (JsonException) { return new(); }
    }

    /// <summary>Reads one of this PC's own copies of settings.json with every value it holds. Nothing is written.</summary>
    public static AppSettings ReadCopy(string path)
    {
        var settings = ReadChecked(MochiDock.Core.SettingsTransfer.Parse(File.ReadAllText(path)).Settings);
        FlushAsync().GetAwaiter().GetResult();
        settings.MyDays = MochiDock.Core.MyDays.Restore(DaysOf(ReadCurrentJson()), settings.MyDays, DateTimeOffset.UtcNow);
        return settings;
    }

    private static List<MochiDock.Core.MyDay> DaysOf(JsonObject? settings)
    {
        try { return MochiDock.Core.MyDays.Clean(settings?[nameof(AppSettings.MyDays)]?.Deserialize<List<MochiDock.Core.MyDay?>>(), DateTimeOffset.UtcNow); }
        catch (JsonException) { return new(); }
    }

    private static AppSettings ReadChecked(JsonObject imported)
    {
        var settings = imported.Deserialize<AppSettings>() ?? throw new JsonException("Settings must be an object.");
        if (!MochiDock.Core.SettingsValidation.IsValidPort(settings.GowaPort) || !MochiDock.Core.SettingsValidation.IsValidPort(settings.WebhookPort) ||
            !double.IsFinite(settings.TopMargin) || !double.IsFinite(settings.CapsuleScrollSpeed))
            throw new JsonException("Invalid port or display value in settings.");
        Prepare(settings, strict: true, HasGowaSession());
        // The webhook token is never exported; a PC without one gets a fresh token, as on a normal start.
        if (string.IsNullOrWhiteSpace(settings.RemoteWebhookToken)) settings.RemoteWebhookToken = GowaService.NewWebhookToken();
        return settings;
    }

    /// <summary>
    /// The one clean-up and migration path for settings, shared by startup <see cref="Load"/> and <see cref="ReadImport"/> so the
    /// two cannot drift apart: fills missing or null values (<see cref="AppSettings.Normalize"/>), migrates old prayer sound,
    /// tab, WhatsApp, taskbar and temperature settings, and clamps the lyric offset. With <paramref name="strict"/> (an import)
    /// an invalid IMAP account or prayer sound mode throws <see cref="JsonException"/> before anything is saved; at startup
    /// those values are kept or normalized so a damaged file never stops the app.
    /// </summary>
    internal static void Prepare(AppSettings settings, bool strict, bool hasGowaSession)
    {
        settings.Normalize();
        if (strict)
        {
            foreach (var account in settings.ImapAccounts)
            {
                string problem = MochiDock.Core.ImapAccountPolicy.Validate(account.Address, account.Host, account.Port);
                if (problem.Length > 0) throw new JsonException($"Invalid IMAP account in settings: {problem}");
            }
        }
        if (settings.PrayerAudioVersion == 0)
        {
            settings.PrayerSoundMode = MochiDock.Core.PrayerTime.MigrateSound(settings.EnableAdhanAudio, settings.PrayerSoundMode);
            settings.PrayerAudioVersion = 1;
        }
        if (strict && settings.PrayerSoundMode is not ("Silent" or "Tone" or "Adzan")) throw new JsonException("Invalid prayer sound mode.");
        settings.PrayerSoundMode = MochiDock.Core.PrayerTime.NormalizeSound(settings.PrayerSoundMode);
        settings.PrayerAudioVersion = 2;
        settings.LyricsOffsetMs = MochiDock.Core.LyricOffset.Clamp(settings.LyricsOffsetMs);
        settings.MigrateTasksTab();
        settings.MigrateWhatsAppOptIn(hasGowaSession);
        settings.MigrateTaskbarItems();
        settings.MigrateTempThresholds();
    }

    /// <summary>Saves imported settings, even over a settings file that failed to load (an explicit user action).</summary>
    public static void CommitImport(AppSettings settings)
    {
        FlushAsync().GetAwaiter().GetResult();
        AtomicJsonStore.SaveJson(SettingsPath, JsonSerializer.Serialize(settings), explicitImport: true);
    }

    /// <summary>
    /// Saves an import, after forgetting the saved passwords of every server it changes (see <see cref="MochiDock.Core.SavedLoginPolicy"/>).
    /// Returns what has to be signed in to again. When a password cannot be deleted it throws and the settings stay as they are.
    /// </summary>
    public static IReadOnlyList<string> CommitImport(ImportedSettings import)
    {
        var signInAgain = new List<string>();
        foreach (string address in import.MovedMailAccounts)
        {
            bool saved = MailCredentialStore.Default.Load(address) != null;
            if (MailCredentialStore.Default.RemoveOrError(address) is { } error)
                throw new IOException($"The file changes the mail server of {address}, and its saved password could not be deleted: {error}");
            if (saved) signInAgain.Add(address);
        }
        if (import.WhatsAppServerMoved)
        {
            bool saved = GowaCredentialStore.Load() != null;
            if (GowaCredentialStore.ClearOrError() is { } error)
                throw new IOException("The file changes the WhatsApp server, and its saved login could not be deleted: " + error);
            if (saved) signInAgain.Add("the WhatsApp server");
        }
        CommitImport(import.Settings);
        return signInAgain;
    }

    /// <summary>Reads and saves an import in one step. Returns the saved settings and the file's tasks (not applied here).</summary>
    public static ImportedSettings Import(string path)
    {
        var import = ReadImport(path);
        CommitImport(import);
        return import;
    }

    /// <summary>The saved settings.json as JSON, or null when it is missing or unreadable (local-only keys then fall back to defaults).</summary>
    private static JsonObject? ReadCurrentJson()
    {
        try { return File.Exists(SettingsPath) ? JsonNode.Parse(File.ReadAllText(SettingsPath)) as JsonObject : null; }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { AppLog.Warn("Settings", ex); return null; }
    }
}
