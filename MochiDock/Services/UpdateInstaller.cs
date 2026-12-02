using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using MochiDock.Core;
using Microsoft.Win32;

namespace MochiDock.Services;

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

    public static string Folder => Path.Combine(AppDataPaths.ProgramData, "Updates");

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
    /// Downloads the setup to the Updates folder, hashing as it goes, and returns its path once its size and SHA-256 match the release.
    /// A mismatch deletes the file and throws <see cref="UpdateVerificationException"/>; a cancel or failure leaves no partial file.
    /// </summary>
    public async Task<string> DownloadAsync(UpdateInstallerAsset asset, IProgress<(long Done, long Total)>? progress, CancellationToken ct)
    {
        if (!asset.DownloadUrl.StartsWith(UpdateFeed.DownloadPrefix, StringComparison.Ordinal) || Path.GetFileName(asset.Name) != asset.Name)
            throw new UpdateVerificationException("The update does not come from MochiDock's releases, so it was not downloaded.");
        EnsureProtectedStagingFolder();
        string path = Path.Combine(Folder, asset.Name), partial = path + ".part";
        try
        {
            using var response = await _http.GetAsync(asset.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            if (response.RequestMessage?.RequestUri is { } final && final.Scheme != Uri.UriSchemeHttps)
                throw new UpdateVerificationException("The update was not served over a secure connection, so it was not installed.");
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long done = 0;
            await using (var source = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
            await using (var target = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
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
            File.Move(partial, path, overwrite: true);
            return path;
        }
        catch
        {
            TryDelete(partial);
            throw;
        }
    }

    /// <summary>Starts the verified setup silently; it closes MochiDock, installs over it and starts it again.</summary>
    public static bool Launch(string setupPath)
    {
        string fullSetup = Path.GetFullPath(setupPath);
        string expectedDir = Path.GetFullPath(Folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!fullSetup.StartsWith(expectedDir, StringComparison.OrdinalIgnoreCase))
            throw new UpdateVerificationException("Refusing to launch an update outside the protected staging folder.");
        if (!AppDataPaths.IsRedirected && ((File.GetAttributes(Folder) & FileAttributes.ReparsePoint) != 0 || (File.GetAttributes(fullSetup) & FileAttributes.ReparsePoint) != 0))
            throw new UpdateVerificationException("Refusing to launch an update through a symbolic link or junction.");
        using var process = Process.Start(new ProcessStartInfo(fullSetup, SetupArguments) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(fullSetup) });
        return process != null;
    }

    /// <summary>Removes setups left from an earlier update (run at startup; the running copy is already the new one).</summary>
    public static void CleanUp()
    {
        foreach (string dir in new[] { Folder, Path.Combine(AppDataPaths.Local, "Updates") })
        {
            try
            {
                if (!Directory.Exists(dir)) continue;
                foreach (var file in Directory.EnumerateFiles(dir)) TryDelete(file);
            }
            catch (Exception ex) { AppLog.Warn("Update", ex); }
        }
    }

    private static void EnsureProtectedStagingFolder()
    {
        Directory.CreateDirectory(Folder);
        if (AppDataPaths.IsRedirected) return;
        if ((File.GetAttributes(Folder) & FileAttributes.ReparsePoint) != 0)
            throw new UpdateVerificationException("The update staging folder cannot be a symbolic link or junction.");
        if (!OperatingSystem.IsWindows()) return;

        // Protect the staging folder with Administrators + SYSTEM Full Control only (no standard-user write access).
        if (!ConvertStringSecurityDescriptorToSecurityDescriptorW("D:P(A;OICI;FA;;;BA)(A;OICI;FA;;;SY)", 1 /* SDDL_REVISION_1 */, out IntPtr sd, out _))
            throw new UpdateVerificationException($"Could not build ACL for update staging folder ({Marshal.GetLastWin32Error()}).");
        try
        {
            if (!GetSecurityDescriptorDacl(sd, out bool daclPresent, out IntPtr dacl, out _) || !daclPresent)
                throw new UpdateVerificationException("Could not extract DACL for update staging folder.");
            uint err = SetNamedSecurityInfoW(Folder, 1 /* SE_FILE_OBJECT */, 0x00000004u /* DACL_SECURITY_INFORMATION */ | 0x80000000u /* PROTECTED_DACL_SECURITY_INFORMATION */, IntPtr.Zero, IntPtr.Zero, dacl, IntPtr.Zero);
            if (err != 0)
                throw new UpdateVerificationException($"Could not secure update staging folder (Win32 {err}).");
        }
        finally
        {
            LocalFree(sd);
        }
    }

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool ConvertStringSecurityDescriptorToSecurityDescriptorW(string stringSecurityDescriptor, uint stringSDRevision, out IntPtr securityDescriptor, out uint securityDescriptorSize);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool GetSecurityDescriptorDacl(IntPtr pSecurityDescriptor, out bool lpbDaclPresent, out IntPtr pDacl, out bool lpbDaclDefaulted);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern uint SetNamedSecurityInfoW(string pObjectName, int objectType, uint securityInfo, IntPtr psidOwner, IntPtr psidGroup, IntPtr pDacl, IntPtr pSacl);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr hMem);

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception ex) { AppLog.Warn("Update", ex); }
    }
}
