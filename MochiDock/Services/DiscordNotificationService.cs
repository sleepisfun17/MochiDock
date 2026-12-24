using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MochiDock.Core;
using MochiDock.Models;

namespace MochiDock.Services;

/// <summary>
/// Reads Windows toast notifications (UserNotificationListener). Discord's go to the Discord card; those of the apps the user
/// watches (Settings > Discord & Other Apps) go to the Apps card. Every app seen is remembered for the settings picker.
/// </summary>
public class DiscordNotificationService
{
    private UserNotificationListener? _listener;
    private readonly HashSet<uint> _seenIds = new();
    // The Discord toasts shown in the dock, so their dock items can go when the toast leaves Action Center.
    private readonly ToastPresence _discordToasts = new();
    private CancellationTokenSource? _cts;
    private readonly object _gate = new();
    private IReadOnlyList<WatchedApp> _watched = Array.Empty<WatchedApp>();
    private bool _watchAll;
    private List<WatchedApp> _recentApps = new();

    public event Action<DiscordNotification>? MessageReceived;
    /// <summary>A Discord toast left Action Center (read in Discord, dismissed or cleared); the argument is its toast id.</summary>
    public event Action<uint>? MessageRemoved;
    public event Action<AppNotification>? AppMessageReceived;
    /// <summary>Raised (on the polling thread) when an app not seen before sends a notification.</summary>
    public event Action? RecentAppsChanged;
    /// <summary>Raised when <see cref="AccessAllowed"/> is determined or changes.</summary>
    public event Action? AccessChanged;

    private readonly NotificationAccessWatch _access = new();

    /// <summary>Null until the listener starts; false while Windows denies notification access. Followed while running.</summary>
    public bool? AccessAllowed => _access.Allowed;

    /// <summary>Apps whose notifications were seen since MochiDock started, newest first (Discord excluded).</summary>
    public IReadOnlyList<WatchedApp> RecentApps { get { lock (_gate) return _recentApps.ToList(); } }

    public void SetWatchedApps(IEnumerable<WatchedApp>? apps, bool watchAll = false)
    {
        lock (_gate)
        {
            _watched = (apps ?? Array.Empty<WatchedApp>()).ToList();
            _watchAll = watchAll;
        }
    }

    /// <summary>Asks for access (on the UI thread, as Windows requires) and starts reading. While it is denied, it waits for the user to allow it.</summary>
    public async Task StartAsync()
    {
        bool allowed = false;
        try
        {
            _listener = UserNotificationListener.Current;
            if (_listener == null) return;
            allowed = await _listener.RequestAccessAsync() == UserNotificationListenerAccessStatus.Allowed;
        }
        catch (Exception ex) { AppLog.Warn("Notifications", ex); }
        FollowAccess(allowed);
        if (_listener == null) return;

        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        _ = Task.Run(() => PollLoopAsync(token));
    }

    private void FollowAccess(bool allowed)
    {
        switch (_access.Update(allowed, DateTimeOffset.UtcNow))
        {
            case NotificationAccessWatch.Step.Connect:
                AppLog.Info("Notifications", "Windows allows notification access.");
                _seeded = false;
                AccessChanged?.Invoke();
                break;
            case NotificationAccessWatch.Step.Lost:
                AppLog.Warn("Notifications", "Windows does not allow notification access; Discord and other apps cannot be shown until it does.");
                AccessChanged?.Invoke();
                break;
        }
    }

    // Set once the notifications already there were read; until that works nothing is announced, or old ones would look new.
    private bool _seeded;

    // Remembers the notifications already there, so past ones are not announced, and their apps for the settings picker.
    private async Task SeedAsync()
    {
        if (_listener == null) return;
        var existing = await _listener.GetNotificationsAsync(NotificationKinds.Toast);
        bool seededRecent = false;
        foreach (var n in existing)
        {
            _seenIds.Add(n.Id);
            string appName = ReadOrEmpty(() => n.AppInfo?.DisplayInfo?.DisplayName);
            string aumid = ReadOrEmpty(() => n.AppInfo?.AppUserModelId);
            if ((appName.Length > 0 || aumid.Length > 0) &&
                !AppNotificationFilter.IsDiscord(appName, aumid) &&
                !AppNotificationFilter.IsSelf(appName, aumid))
            {
                lock (_gate)
                {
                    _recentApps = AppNotificationFilter.Remember(_recentApps, new WatchedApp(appName, aumid));
                    seededRecent = true;
                }
            }
        }
        _seeded = true;
        if (seededRecent) RecentAppsChanged?.Invoke();
    }

    /// <summary>
    /// Windows throws (NotImplementedException) when asked about an app that is not registered. Such a notification has no name; it must not
    /// stop the others from being read.
    /// </summary>
    internal static string ReadOrEmpty(Func<string?> read)
    {
        try { return read() ?? ""; }
        catch (Exception ex) when (ex is NotImplementedException or System.Runtime.InteropServices.COMException or InvalidOperationException or ArgumentException or UnauthorizedAccessException or FileNotFoundException) { return ""; }
    }

    public void Stop()
    {
        _cts?.Cancel();
    }

    private readonly HashSet<uint> _currentIds = new();

    private async Task PollLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                if (_listener != null && _access.IsCheckDue(DateTimeOffset.UtcNow))
                    FollowAccess(_listener.GetAccessStatus() == UserNotificationListenerAccessStatus.Allowed);
                if (_listener != null && AccessAllowed == true && !_seeded) await SeedAsync();
                if (_listener != null && AccessAllowed == true)
                {
                    var notifs = await _listener.GetNotificationsAsync(NotificationKinds.Toast);
                    // Forget ids no longer in the action centre, so the set does not grow for the whole session.
                    _currentIds.Clear();
                    foreach (var n in notifs) _currentIds.Add(n.Id);
                    _seenIds.IntersectWith(_currentIds);
                    foreach (var removedId in _discordToasts.TakeRemoved(_currentIds))
                        MessageRemoved?.Invoke(removedId);
                    foreach (var n in notifs)
                    {
                        if (_seenIds.Contains(n.Id)) continue;
                        _seenIds.Add(n.Id);

                        string appName = ReadOrEmpty(() => n.AppInfo?.DisplayInfo?.DisplayName);
                        string aumid = ReadOrEmpty(() => n.AppInfo?.AppUserModelId);

                        if (!AppNotificationFilter.IsDiscord(appName, aumid))
                        {
                            await HandleOtherAppAsync(n, appName, aumid).ConfigureAwait(false);
                            continue;
                        }
                        {
                            var toastBinding = n.Notification?.Visual?.GetBinding(KnownNotificationBindings.ToastGeneric);
                            if (toastBinding != null)
                            {
                                var texts = toastBinding.GetTextElements();
                                string rawSender = texts.Count > 0 ? texts[0].Text : "Discord";
                                string message = texts.Count > 1 ? texts[1].Text : "";

                                string channelOrServer = "";
                                bool isDm = true;

                                // DMs typically have sender name directly, servers often format like "User (Server #channel)" or "Server Name"
                                if (rawSender.Contains("(#") || rawSender.Contains(" in "))
                                {
                                    isDm = false;
                                    channelOrServer = rawSender;
                                }

                                _discordToasts.Track(n.Id);
                                MessageReceived?.Invoke(new DiscordNotification
                                {
                                    ToastId = n.Id,
                                    Sender = rawSender,
                                    Message = message,
                                    ChannelOrServer = channelOrServer,
                                    IsDirectMessage = isDm,
                                    Timestamp = DateTime.Now
                                });
                            }
                        }
                    }
                }
            }
            catch (Exception ex) { AppLog.Warn("Notifications", ex); }

            try
            {
                await Task.Delay(1200, token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task HandleOtherAppAsync(UserNotification n, string appName, string aumid)
    {
        if ((appName.Length == 0 && aumid.Length == 0) || AppNotificationFilter.IsSelf(appName, aumid)) return;
        WatchedApp? match;
        bool newApp;
        lock (_gate)
        {
            var seen = new WatchedApp(appName, aumid);
            newApp = !_recentApps.Any(r => AppNotificationFilter.Same(r, seen));
            _recentApps = AppNotificationFilter.Remember(_recentApps, seen);
            match = AppNotificationFilter.Match(appName, aumid, _watched, _watchAll);
        }
        if (newApp) RecentAppsChanged?.Invoke();
        if (match == null) return;

        var binding = n.Notification?.Visual?.GetBinding(KnownNotificationBindings.ToastGeneric);
        string name = appName.Length > 0 ? appName : match.Name;
        var (title, message) = AppNotificationFilter.Split(binding?.GetTextElements().Select(t => t.Text), name);
        AppMessageReceived?.Invoke(new AppNotification
        {
            AppName = name,
            Aumid = aumid,
            Title = title,
            Message = message,
            Icon = await LoadLogoAsync(n).ConfigureAwait(false),
            Timestamp = DateTime.Now
        });
    }

    private static async Task<ImageSource?> LoadLogoAsync(UserNotification n)
    {
        try
        {
            var reference = n.AppInfo?.DisplayInfo?.GetLogo(new Windows.Foundation.Size(64, 64));
            if (reference == null) return null;
            using var stream = await reference.OpenReadAsync();
            using var managed = stream.AsStreamForRead();
            var memory = new MemoryStream();
            await managed.CopyToAsync(memory).ConfigureAwait(false);
            memory.Position = 0;
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = 64;
            image.StreamSource = memory;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) { AppLog.Warn("Notifications", ex); return null; }
    }

    /// <summary>Brings up a watched app through its Start-menu entry (AUMID).</summary>
    public static void OpenApp(string aumid)
    {
        if (string.IsNullOrWhiteSpace(aumid)) return;
        ShellLauncher.OpenStartMenuApp(aumid);
    }

    public void OpenDiscord()
    {
        // Through the protocol when Discord registered one; otherwise bring an open Discord window forward.
        if (ShellLauncher.HasProtocolHandler("discord") && ShellLauncher.OpenUri("discord://")) return;
        try
        {
            var procs = Process.GetProcessesByName("Discord");
            try
            {
                if (procs.Length > 0 && procs[0].MainWindowHandle is var hwnd && hwnd != IntPtr.Zero) SetForegroundWindow(hwnd);
            }
            finally
            {
                foreach (var p in procs) p.Dispose();
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
}
