using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Win32;
using MochiDock.Core;

namespace MochiDock.Services;

public sealed record AmdAdapterInfo(
    string SubkeyName,
    string RegistryPath,
    string AdapterName,
    string? ProviderName,
    IReadOnlyList<AmdCustomResolutionEntry> Entries,
    bool HasBackup);

public sealed record AmdApplyResult(bool Success, bool RestartRequired, string Message);

/// <summary>
/// Manages AMD GPU-scaled custom resolutions in <c>DALNonStandardModesBCD1</c>,
/// handles one-time stock backup, UAC elevation fallback via CLI, and SetupAPI driver restart.
/// </summary>
public sealed class AmdCustomResolutionService
{
    public const string ApplyCliFlag = "--apply-amd-res";
    public const string RestoreCliFlag = "--restore-amd-res";

    private static readonly JsonSerializerOptions IndentedJson = new() { WriteIndented = true };

    private sealed class ApplyPayload
    {
        public string SubkeyName { get; set; } = "";
        public List<AmdCustomResolutionEntry> Entries { get; set; } = new();
    }

    private static string StorageDir => Path.Combine(AppDataPaths.Local, "AmdCustomRes");

    private static string GetBackupPath(string subkeyName)
    {
        string safe = string.Concat(subkeyName.Split(Path.GetInvalidFileNameChars()));
        return Path.Combine(StorageDir, $"backup_{safe}.json");
    }

    public static bool IsElevated()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator);
    }

    public bool HasBackup(string subkeyName) =>
        !string.IsNullOrWhiteSpace(subkeyName) && File.Exists(GetBackupPath(subkeyName));

    public AmdAdapterInfo? DetectAdapter()
    {
        try
        {
            using var classKey = Registry.LocalMachine.OpenSubKey(AmdCustomResolutionCodec.RegistryClassPath, writable: false);
            if (classKey == null) return null;

            foreach (string subkeyName in classKey.GetSubKeyNames())
            {
                if (!IsAdapterSubkeyName(subkeyName)) continue;
                using var subkey = classKey.OpenSubKey(subkeyName, writable: false);
                if (subkey == null) continue;

                string? provider = subkey.GetValue("ProviderName") as string;
                string? driverDesc = subkey.GetValue("DriverDesc") as string;
                if (!AmdCustomResolutionCodec.IsAmdDisplayAdapter(provider, driverDesc)) continue;

                byte[]? raw = subkey.GetValue(AmdCustomResolutionCodec.ValueName) as byte[];
                var entries = raw != null ? AmdCustomResolutionCodec.DecodeAll(raw) : Array.Empty<AmdCustomResolutionEntry>();
                string fullPath = $@"HKLM\{AmdCustomResolutionCodec.RegistryClassPath}\{subkeyName}";
                string adapterName = !string.IsNullOrWhiteSpace(driverDesc) ? driverDesc : "AMD Radeon Graphics";

                return new AmdAdapterInfo(
                    subkeyName,
                    fullPath,
                    adapterName,
                    provider,
                    entries,
                    HasBackup(subkeyName));
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("AmdCustomRes", ex);
        }

        return null;
    }

    public async Task<AmdApplyResult> ApplyEntriesAsync(string subkeyName, IReadOnlyList<AmdCustomResolutionEntry> entries)
    {
        if (string.IsNullOrWhiteSpace(subkeyName))
            return new AmdApplyResult(false, false, "No AMD display adapter subkey selected.");

        SensorService.BeginDriverReset();
        try
        {
            return IsElevated()
                ? await Task.Run(() => ApplyEntriesDirect(subkeyName, entries))
                : await Task.Run(() => RunElevatedApply(subkeyName, entries));
        }
        finally
        {
            await Task.Delay(1500);
            SensorService.EndDriverReset();
        }
    }

    public async Task<AmdApplyResult> RestoreBackupAsync(string subkeyName)
    {
        if (string.IsNullOrWhiteSpace(subkeyName))
            return new AmdApplyResult(false, false, "No AMD display adapter subkey selected.");

        if (!HasBackup(subkeyName))
            return new AmdApplyResult(false, false, "No stock backup exists yet for this adapter.");

        SensorService.BeginDriverReset();
        try
        {
            return IsElevated()
                ? await Task.Run(() => RestoreBackupDirect(subkeyName))
                : await Task.Run(() => RunElevatedCli(RestoreCliFlag, subkeyName));
        }
        finally
        {
            await Task.Delay(1500);
            SensorService.EndDriverReset();
        }
    }

    public AmdApplyResult ApplyEntriesDirect(string subkeyName, IReadOnlyList<AmdCustomResolutionEntry> entries)
    {
        try
        {
            using var classKey = Registry.LocalMachine.OpenSubKey(AmdCustomResolutionCodec.RegistryClassPath, writable: true);
            using var subkey = classKey?.OpenSubKey(subkeyName, writable: true);
            if (subkey == null)
                return new AmdApplyResult(false, false, $"Could not open registry subkey {subkeyName} for writing.");

            string adapterName = subkey.GetValue("DriverDesc") as string ?? "AMD Radeon Graphics";
            EnsureBackupCreated(subkey, subkeyName, adapterName);

            byte[] encoded = AmdCustomResolutionCodec.EncodeAll(entries);
            if (encoded.Length == 0)
            {
                subkey.DeleteValue(AmdCustomResolutionCodec.ValueName, throwOnMissingValue: false);
            }
            else
            {
                subkey.SetValue(AmdCustomResolutionCodec.ValueName, encoded, RegistryValueKind.Binary);
            }

            var reload = DisplayDriverReloader.RestartDisplayAdapter(subkeyName);
            if (!reload.Success)
            {
                return new AmdApplyResult(false, reload.RestartRequired, reload.ErrorMessage ?? "Failed to restart display driver.");
            }

            return reload.RestartRequired
                ? new AmdApplyResult(true, true, "Saved custom resolutions. Windows requires a reboot for the driver change to take effect.")
                : new AmdApplyResult(true, false, $"Applied {entries.Count} custom resolution(s) and restarted the AMD display driver.");
        }
        catch (Exception ex)
        {
            AppLog.Warn("AmdCustomRes", ex);
            return new AmdApplyResult(false, false, ex.Message);
        }
    }

    public AmdApplyResult RestoreBackupDirect(string subkeyName)
    {
        try
        {
            var backup = LoadBackup(subkeyName);
            if (backup == null)
                return new AmdApplyResult(false, false, "No backup file found for this adapter.");

            using var classKey = Registry.LocalMachine.OpenSubKey(AmdCustomResolutionCodec.RegistryClassPath, writable: true);
            using var subkey = classKey?.OpenSubKey(subkeyName, writable: true);
            if (subkey == null)
                return new AmdApplyResult(false, false, $"Could not open registry subkey {subkeyName} for writing.");

            if (backup.ValueExisted)
            {
                byte[] original = Convert.FromBase64String(backup.OriginalBase64 ?? "");
                subkey.SetValue(AmdCustomResolutionCodec.ValueName, original, RegistryValueKind.Binary);
            }
            else
            {
                subkey.DeleteValue(AmdCustomResolutionCodec.ValueName, throwOnMissingValue: false);
            }

            var reload = DisplayDriverReloader.RestartDisplayAdapter(subkeyName);
            if (!reload.Success)
            {
                return new AmdApplyResult(false, reload.RestartRequired, reload.ErrorMessage ?? "Restored registry backup, but failed to restart display driver.");
            }

            return reload.RestartRequired
                ? new AmdApplyResult(true, true, "Restored stock driver defaults. Windows requires a reboot to finish applying.")
                : new AmdApplyResult(true, false, "Restored stock driver defaults and restarted the AMD display driver.");
        }
        catch (Exception ex)
        {
            AppLog.Warn("AmdCustomRes", ex);
            return new AmdApplyResult(false, false, ex.Message);
        }
    }

    /// <summary>
    /// Handles <c>--apply-amd-res &lt;payload.json&gt;</c> and <c>--restore-amd-res &lt;subkey&gt;</c>
    /// when MochiDock is invoked elevated as a short-lived helper. Returns null for normal GUI launch.
    /// </summary>
    public static int? HandleCliArgs(string[] args)
    {
        if (args == null || args.Length < 2) return null;

        string flag = args[0];
        string arg = args[1];

        if (string.Equals(flag, ApplyCliFlag, StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                if (!File.Exists(arg)) return 1;
                string json = File.ReadAllText(arg);
                var payload = JsonSerializer.Deserialize<ApplyPayload>(json);
                if (payload == null || string.IsNullOrWhiteSpace(payload.SubkeyName)) return 1;

                var service = new AmdCustomResolutionService();
                var result = service.ApplyEntriesDirect(payload.SubkeyName, payload.Entries);
                return result.Success ? (result.RestartRequired ? 2 : 0) : 1;
            }
            catch (Exception ex)
            {
                AppLog.Warn("AmdCustomRes", ex);
                return 1;
            }
        }

        if (string.Equals(flag, RestoreCliFlag, StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var service = new AmdCustomResolutionService();
                var result = service.RestoreBackupDirect(arg);
                return result.Success ? (result.RestartRequired ? 2 : 0) : 1;
            }
            catch (Exception ex)
            {
                AppLog.Warn("AmdCustomRes", ex);
                return 1;
            }
        }

        return null;
    }

    private static AmdApplyResult RunElevatedApply(string subkeyName, IReadOnlyList<AmdCustomResolutionEntry> entries)
    {
        Directory.CreateDirectory(StorageDir);
        string payloadPath = Path.Combine(StorageDir, $"apply_{Guid.NewGuid():N}.json");
        try
        {
            var payload = new ApplyPayload
            {
                SubkeyName = subkeyName,
                Entries = new List<AmdCustomResolutionEntry>(entries)
            };
            File.WriteAllText(payloadPath, JsonSerializer.Serialize(payload));
            return RunElevatedCli(ApplyCliFlag, payloadPath);
        }
        finally
        {
            try { if (File.Exists(payloadPath)) File.Delete(payloadPath); } catch { }
        }
    }

    private static AmdApplyResult RunElevatedCli(string flag, string argument)
    {
        string? exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath))
            return new AmdApplyResult(false, false, "Could not locate MochiDock executable for elevation.");

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = $"{flag} \"{argument}\"",
                Verb = "runas",
                UseShellExecute = true
            };

            using var process = Process.Start(psi);
            if (process == null)
                return new AmdApplyResult(false, false, "Could not start elevated helper process.");

            process.WaitForExit();
            return process.ExitCode switch
            {
                0 => new AmdApplyResult(true, false, "Applied changes and restarted the AMD display driver."),
                2 => new AmdApplyResult(true, true, "Applied changes. Windows requires a reboot to finish."),
                _ => new AmdApplyResult(false, false, $"Elevated helper exited with code {process.ExitCode}.")
            };
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) // ERROR_CANCELLED
        {
            return new AmdApplyResult(false, false, "Administrator permission prompt was cancelled.");
        }
        catch (Exception ex)
        {
            AppLog.Warn("AmdCustomRes", ex);
            return new AmdApplyResult(false, false, ex.Message);
        }
    }

    private static void EnsureBackupCreated(RegistryKey subkey, string subkeyName, string adapterName)
    {
        string backupPath = GetBackupPath(subkeyName);
        if (File.Exists(backupPath)) return;

        Directory.CreateDirectory(StorageDir);
        object? raw = subkey.GetValue(AmdCustomResolutionCodec.ValueName);
        var backup = new AmdCustomResolutionBackup
        {
            SubkeyName = subkeyName,
            AdapterName = adapterName,
            ValueExisted = raw is byte[],
            OriginalBase64 = raw is byte[] bytes ? Convert.ToBase64String(bytes) : null,
            CapturedAtUtc = DateTimeOffset.UtcNow
        };

        string tempPath = backupPath + ".tmp";
        File.WriteAllText(tempPath, JsonSerializer.Serialize(backup, IndentedJson));
        File.Move(tempPath, backupPath, overwrite: true);
    }

    private static AmdCustomResolutionBackup? LoadBackup(string subkeyName)
    {
        string backupPath = GetBackupPath(subkeyName);
        if (!File.Exists(backupPath)) return null;
        return JsonSerializer.Deserialize<AmdCustomResolutionBackup>(File.ReadAllText(backupPath));
    }

    private static bool IsAdapterSubkeyName(string name) =>
        name.Length == 4 &&
        char.IsAsciiDigit(name[0]) &&
        char.IsAsciiDigit(name[1]) &&
        char.IsAsciiDigit(name[2]) &&
        char.IsAsciiDigit(name[3]);
}
