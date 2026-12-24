using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using MochiDock.Models;

namespace MochiDock.Services;

public class FileShelfService
{
    private static readonly string DropFolder = Path.Combine(AppDataPaths.Local, "PairedDrop");

    public ObservableCollection<ShelfFileItem> ShelfFiles { get; } = new();

    private readonly PhoneDropServer _server = new(DropFolder);
    public int Port => 47824;
    public string LocalIpAddress { get; set; } = "";
    public string DropUrl => _server.Url;
    public bool IsRunning => _server.IsRunning;
    public string Status => _server.Status;
    public bool HasPendingApproval => _server.HasPendingApproval;
    public event Action? Changed;
    /// <summary>Puts text from a phone on the clipboard; runs on the UI thread.</summary>
    public Func<string, bool>? PhoneTextReceived { get; set; }
    /// <summary>A file arrived from a phone (not one added by hand).</summary>
    public event Action? PhoneFileReceived;
    public event Action<DropProposal>? ApprovalRequested;
    public static string[] GetAddresses() => System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
        .Where(n => n.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up &&
            n.NetworkInterfaceType != System.Net.NetworkInformation.NetworkInterfaceType.Loopback &&
            n.NetworkInterfaceType != System.Net.NetworkInformation.NetworkInterfaceType.Tunnel)
        .SelectMany(n => n.GetIPProperties().UnicastAddresses)
        .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a.Address))
        .Select(a => a.Address.ToString()).Distinct().ToArray();
    public FileShelfService()
    {
        LocalIpAddress = GetAddresses().FirstOrDefault() ?? "";
        _server.Changed += OnServerChanged;
        _server.ApprovalRequested += proposal => ApprovalRequested?.Invoke(proposal);
        _server.TextReceived = async text =>
        {
            var dispatcher = App.Current?.Dispatcher;
            return dispatcher is { HasShutdownStarted: false } && await dispatcher.InvokeAsync(() => PhoneTextReceived?.Invoke(text) == true);
        };
        _server.FileReceived += path =>
        {
            var dispatcher = App.Current?.Dispatcher;
            if (dispatcher != null && !dispatcher.HasShutdownStarted)
                dispatcher.BeginInvoke(() => { AddFile(path); PhoneFileReceived?.Invoke(); });
        };
    }
    private bool _wasRunning;
    // Any thread. When Phone Drop stops, by hand or after 15 idle minutes, nothing stays offered for the next session.
    private void OnServerChanged()
    {
        bool running = _server.IsRunning, stopped = _wasRunning && !running;
        _wasRunning = running;
        if (stopped)
        {
            _server.SetShared([]);
            App.Current?.Dispatcher.BeginInvoke(() =>
            {
                foreach (var item in ShelfFiles) item.IsShared = false;
                SetSharedTexts([]);
            });
        }
        Changed?.Invoke();
    }
    private readonly List<ClipboardHistoryItem> _sharedTexts = new();
    /// <summary>The copied texts offered to the phone.</summary>
    public IReadOnlyList<ClipboardHistoryItem> SharedTexts => _sharedTexts;
    /// <summary>Offers exactly these copied texts to the phone. Call on the UI thread.</summary>
    public void SetSharedTexts(IEnumerable<ClipboardHistoryItem> items)
    {
        var next = items.Where(i => !i.IsImage).ToList();
        foreach (var item in _sharedTexts) item.IsShared = false;
        _sharedTexts.Clear();
        _sharedTexts.AddRange(next);
        foreach (var item in next) item.IsShared = true;
        _server.SetSharedTexts(next.Select(i => new SharedText(i.Id, i.Text)));
        SharedTextsChanged?.Invoke();
    }
    public event Action? SharedTextsChanged;

    /// <summary>Offers a file to the phone, or takes it back.</summary>
    public void SetShared(ShelfFileItem item, bool shared)
    {
        item.IsShared = shared;
        ShareChosen();
    }
    private void ShareChosen() => _server.SetShared(ShelfFiles.Where(f => f.IsShared).Select(f => new SharedFile(f.Id, f.FilePath)));
    public Task StartServerAsync()
    {
        if (!GetAddresses().Contains(LocalIpAddress)) throw new InvalidOperationException("Select an available LAN IPv4 address.");
        return _server.StartAsync(IPAddress.Parse(LocalIpAddress), Port);
    }
    /// <summary>How the phone's page looks; an open page follows it.</summary>
    public PhoneDropAssets? PageLook { set => _server.Look = value; }
    public Task StopServerAsync() => _server.StopAsync();
    public bool Answer(string id, bool approved) => _server.Answer(id, approved);
    public void AddFile(string path)
    {
        if (!File.Exists(path)) return;
        var fi = new FileInfo(path);

        // Avoid duplicate paths
        foreach (var item in ShelfFiles)
        {
            if (item.FilePath.Equals(path, StringComparison.OrdinalIgnoreCase)) return;
        }

        ShelfFiles.Insert(0, new ShelfFileItem
        {
            FilePath = path,
            FileSizeBytes = fi.Length
        });
    }

    public void RemoveFile(ShelfFileItem item)
    {
        ShelfFiles.Remove(item);
        ShareChosen();
    }

    public void ClearShelf()
    {
        ShelfFiles.Clear();
        ShareChosen();
    }

}
