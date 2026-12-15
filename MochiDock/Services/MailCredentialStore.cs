using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace MochiDock.Services;

/// <summary>
/// App passwords for the IMAP mail accounts, keyed by address. Sealed with Windows DPAPI for the current user in
/// %LocalAppData%\MochiDock\mail-imap.dat; never written to the settings JSON, exports or the log.
/// </summary>
public sealed class MailCredentialStore
{
    private readonly string _path;
    private readonly ISecretProtector _protector;
    private readonly object _gate = new();

    public MailCredentialStore(string? path = null, ISecretProtector? protector = null)
    {
        if (path is not null) ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = path ?? Path.Combine(AppDataPaths.Local, "mail-imap.dat");
        _protector = protector ?? new DpapiProtector();
    }

    public static MailCredentialStore Default { get; } = new();

    private Dictionary<string, string> ReadAll()
    {
        if (!File.Exists(_path)) return new(StringComparer.OrdinalIgnoreCase);
        var json = Encoding.UTF8.GetString(_protector.Unprotect(File.ReadAllBytes(_path)));
        var map = JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? throw new JsonException("Credential store root cannot be null.");
        var result = new Dictionary<string, string>(map.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var kv in map) result[kv.Key] = kv.Value;
        return result;
    }

    private void WriteAll(Dictionary<string, string> map)
    {
        if (map.Count == 0) { if (File.Exists(_path)) File.Delete(_path); return; }
        DpapiProtector.WriteAtomicBytes(_path, _protector.Protect(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(map))));
    }

    public string? Load(string address) => TryLoad(address, out var password, out _) ? password : null;

    public bool TryLoad(string address, out string? password, out bool failed)
    {
        password = null;
        failed = false;
        if (string.IsNullOrWhiteSpace(address)) return false;
        lock (_gate)
        {
            try
            {
                if (ReadAll().TryGetValue(address.Trim(), out var p))
                {
                    password = p;
                    return true;
                }
                return false;
            }
            catch (Exception ex)
            {
                AppLog.Warn("Mail", ex);
                failed = true;
                return false;
            }
        }
    }

    public void Save(string address, string password)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(address);
        ArgumentException.ThrowIfNullOrWhiteSpace(password);
        lock (_gate)
        {
            try
            {
                var map = ReadAll();
                map[address.Trim()] = password;
                WriteAll(map);
            }
            catch (Exception ex)
            {
                AppLog.Warn("Mail", ex);
                throw;
            }
        }
    }

    public bool Remove(string address) => RemoveOrError(address) == null;

    public string? RemoveOrError(string address)
    {
        lock (_gate)
        {
            try
            {
                var map = ReadAll();
                if (map.Remove(address.Trim())) WriteAll(map);
                return null;
            }
            catch (Exception ex)
            {
                AppLog.Warn("Mail", ex);
                return ex.Message;
            }
        }
    }
}
