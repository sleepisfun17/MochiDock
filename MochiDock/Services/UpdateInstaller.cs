using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using MochiDock.Core;
using Microsoft.Win32;

namespace MochiDock.Services;

public sealed record VerifiedUpdateSetup
{
    internal VerifiedUpdateSetup(string path, string sha256) { Path = path; Sha256 = sha256; }
    public string Path { get; }
    public string Sha256 { get; }
}

/// <summary>The downloaded setup did not match what the release says it should be; it was deleted and not run.</summary>
public sealed class UpdateVerificationException(string message) : Exception(message);

/// <summary>
/// One-click update: downloads the release's setup from this project's GitHub releases, checks its size and SHA-256 against the
/// digest GitHub reports for the asset, and starts it silently. Only the copy the setup installed updates itself; a portable or
/// development copy is sent to the release page instead.
/// </summary>
public sealed class UpdateInstaller
{
    /// <summary>The setup's fixed AppId (installer/MochiDock.iss); its uninstall key records where MochiDock is installed.</summary>
    public const string AppId = "{6B1E3C52-8F0A-4D7B-9A2E-4C5D7E8F1A93}";

    /// <summary>Silent install, no message boxes or restart prompt, and MochiDock started again when it is done (/RELAUNCH, see the setup's [Run]).</summary>
    public const string SetupArguments = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP- /RELAUNCH";

    private static readonly TimeSpan ReadChunkTimeout = TimeSpan.FromSeconds(30);

    /// <summary>Every update gets a folder of its own, %ProgramData%\MochiDock-Update-&lt;random&gt;, see <see cref="CreateStagingFolder"/>.</summary>
    internal const string StagingPrefix = "MochiDock-Update-";

    /// <summary>Where versions up to 0.38.0 put the setup; only cleaned up now.</summary>
    internal static string LegacyFolder => Path.Combine(AppDataPaths.ProgramData, "Updates");

    private readonly HttpClient _http;

    public UpdateInstaller(HttpClient? http = null)
    {
        _http = http ?? new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        if (http is null) _http.DefaultRequestHeaders.UserAgent.ParseAdd("MochiDock");
    }

    /// <summary>True when this copy runs from the folder the setup installed (its uninstall entry's InstallLocation).</summary>
    public static bool IsInstalledCopy()
    {
        try
        {
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using var key = root.OpenSubKey($@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{AppId}_is1");
                if (key?.GetValue("InstallLocation") is string location && InstallLocation.Matches(location, AppContext.BaseDirectory)) return true;
            }
        }
        catch (Exception ex) { AppLog.Warn("Update", ex); }
        return false;
    }

    /// <summary>
    /// Downloads the setup to a new locked folder, hashing as it goes, and returns its path once its size and SHA-256 match the release.
    /// A mismatch throws <see cref="UpdateVerificationException"/>; a mismatch, cancel or failure deletes the folder.
    /// </summary>
    public async Task<VerifiedUpdateSetup> DownloadAsync(UpdateInstallerAsset asset, IProgress<(long Done, long Total)>? progress, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(asset.Name) ||
            Path.GetFileName(asset.Name) != asset.Name ||
            !asset.Name.StartsWith("MochiDock-Setup-", StringComparison.Ordinal) ||
            !asset.Name.EndsWith(".exe", StringComparison.Ordinal) ||
            !UpdateFeed.IsTrustedDownloadUrl(asset.DownloadUrl, asset.Name) ||
            asset.Size <= 0 || asset.Size > UpdateFeed.MaxInstallerBytes ||
            asset.Sha256.Length != 64 || !asset.Sha256.All(Uri.IsHexDigit))
            throw new UpdateVerificationException("The update does not come from MochiDock's releases, so it was not downloaded.");
        string folder = CreateStagingFolder();
        string path = Path.Combine(folder, asset.Name), partial = path + ".part";
        try
        {
            using var response = await _http.GetAsync(asset.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            if (response.RequestMessage?.RequestUri is not { Scheme: "https" })
                throw new UpdateVerificationException("The update was not served over a secure connection, so it was not installed.");
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long done = 0;
            await using (var source = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
            await using (var target = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[81920];
                int read;
                while (true)
                {
                    using var chunkCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    chunkCts.CancelAfter(ReadChunkTimeout);
                    try
                    {
                        read = await source.ReadAsync(buffer, chunkCts.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                    {
                        throw new TimeoutException("The update download stalled.");
                    }
                    if (read <= 0) break;
                    done += read;
                    if (done > asset.Size) throw new UpdateVerificationException("The download was larger than the release says, so it was not installed.");
                    hash.AppendData(buffer, 0, read);
                    await target.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    progress?.Report((done, asset.Size));
                }
            }
            if (done != asset.Size) throw new UpdateVerificationException("The download was incomplete, so it was not installed. Try again.");
            if (!string.Equals(Convert.ToHexString(hash.GetHashAndReset()), asset.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new UpdateVerificationException("The download didn't match the release's checksum, so it was not installed.");
            File.Move(partial, path);
            return new VerifiedUpdateSetup(path, asset.Sha256);
        }
        catch
        {
            TryDeleteFolder(folder);
            throw;
        }
    }

    /// <summary>
    /// Starts the verified setup silently; it closes MochiDock, installs over it and starts it again. The file is checked once more
    /// while it is held open against changes, so what runs is what was checked. Reads the whole file: not for the UI thread.
    /// </summary>
    public static bool Launch(VerifiedUpdateSetup setup)
    {
        string fullSetup = Path.GetFullPath(setup.Path);
        string? folder = Path.GetDirectoryName(fullSetup);
        if (!IsStagingFolder(folder))
            throw new UpdateVerificationException("Refusing to launch an update outside the protected staging folder.");
        if (!IsTrustedFolder(folder!) || IsReparsePoint(fullSetup))
            throw new UpdateVerificationException("Refusing to launch an update from a folder that other programs can change.");
        using var held = new FileStream(fullSetup, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (!string.Equals(Convert.ToHexString(SHA256.HashData(held)), setup.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new UpdateVerificationException("The downloaded update was changed after it was checked, so it was not installed.");
        using var process = Process.Start(new ProcessStartInfo(fullSetup, SetupArguments) { UseShellExecute = false, WorkingDirectory = folder });
        return process != null;
    }

    /// <summary>Removes setups left from an earlier update (run at startup; the running copy is already the new one).</summary>
    public static void CleanUp()
    {
        try
        {
            if (Directory.Exists(AppDataPaths.ProgramDataRoot))
                foreach (string dir in Directory.EnumerateDirectories(AppDataPaths.ProgramDataRoot, StagingPrefix + "*"))
                    if (IsTrustedFolder(dir)) TryDeleteFolder(dir);   // any other program can make a folder with such a name: leave those alone
        }
        catch (Exception ex) { AppLog.Warn("Update", ex); }

        foreach (string dir in new[] { LegacyFolder, Path.Combine(AppDataPaths.Local, "Updates") })
        {
            try
            {
                if (!Directory.Exists(dir)) continue;
                if (dir == LegacyFolder && !(IsTrustedFolder(AppDataPaths.ProgramData) && IsTrustedFolder(dir))) continue;
                if (IsReparsePoint(Path.GetDirectoryName(dir)) || IsReparsePoint(dir)) continue;
                foreach (var file in Directory.EnumerateFiles(dir))
                {
                    if (IsReparsePoint(file)) continue;
                    if (file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".part", StringComparison.OrdinalIgnoreCase))
                        TryDelete(file);
                }
            }
            catch (Exception ex) { AppLog.Warn("Update", ex); }
        }
    }

    private static bool IsReparsePoint(string? path) =>
        !string.IsNullOrEmpty(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;

    private static bool IsStagingFolder(string? path) =>
        path != null &&
        string.Equals(Path.GetDirectoryName(path), Path.GetFullPath(AppDataPaths.ProgramDataRoot).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase) &&
        Path.GetFileName(path).StartsWith(StagingPrefix, StringComparison.OrdinalIgnoreCase);

    // Tests run without Administrator rights in a scratch folder, so there only links are refused.
    private static bool IsTrustedFolder(string path) =>
        AppDataPaths.IsRedirected ? !IsReparsePoint(path) : ProtectedFolder.IsAdministratorOwned(path);

    /// <summary>
    /// A new, locked folder for one update. Its name is random and it sits directly in %ProgramData%, where other programs cannot
    /// rename or replace it; a fixed folder could have been made, or filled, by another program before the first update.
    /// </summary>
    private static string CreateStagingFolder()
    {
        string path = Path.Combine(AppDataPaths.ProgramDataRoot, StagingPrefix + Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant());
        if (AppDataPaths.IsRedirected) Directory.CreateDirectory(path);
        else ProtectedFolder.CreateNew(path);
        return path;
    }

    private static void TryDeleteFolder(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); }
        catch (Exception ex) { AppLog.Warn("Update", ex); }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception ex) { AppLog.Warn("Update", ex); }
    }
}
