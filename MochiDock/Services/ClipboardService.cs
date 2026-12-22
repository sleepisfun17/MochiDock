using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using MochiDock.Core;
using MochiDock.Models;
using DataFormats = System.Windows.DataFormats;
using IDataObject = System.Windows.IDataObject;

namespace MochiDock.Services;

public class ClipboardService
{
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AddClipboardFormatListener(IntPtr hwnd);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

    private const int WM_CLIPBOARDUPDATE = 0x031D;
    private static readonly int[] CaptureRetryDelaysMs = [0, 30, 60, 120, 200];
    private readonly PinnedClipboardStore _pinnedStore;
    private IntPtr _hwnd = IntPtr.Zero;
    private HwndSource? _hwndSource;
    private string _lastCopiedText = "";
    private bool _enabled;
    private bool _listening;
    private bool _persistPinned;
    private bool _loadedPersistedPinned;
    private int _clipboardUpdateSeq;

    public ClipboardService(PinnedClipboardStore? pinnedStore = null)
    {
        _pinnedStore = pinnedStore ?? PinnedClipboardStore.Default;
    }

    public bool IsEnabled => _enabled;
    public bool PersistPinned => _persistPinned;

    public ObservableCollection<ClipboardHistoryItem> History { get; } = new();

    public void Initialize(Window window, bool enabled = false, bool? persistPinned = null)
    {
        var helper = new WindowInteropHelper(window);
        _hwnd = helper.EnsureHandle();
        _hwndSource = HwndSource.FromHwnd(_hwnd);
        _hwndSource?.AddHook(HwndHook);
        if (persistPinned.HasValue)
            _persistPinned = persistPinned.Value;
        SetEnabled(enabled);
    }

    public void SetEnabled(bool enabled)
    {
        _enabled = enabled;
        if (_hwnd != IntPtr.Zero)
        {
            if (enabled && !_listening)
            {
                _listening = AddClipboardFormatListener(_hwnd);
            }
            else if (!enabled && _listening)
            {
                RemoveClipboardFormatListener(_hwnd);
                _listening = false;
            }
        }

        if (!enabled)
        {
            Interlocked.Increment(ref _clipboardUpdateSeq);
            _lastCopiedText = "";
            _loadedPersistedPinned = false;
            ClearAllHistory();
        }
        else if (_persistPinned && !_loadedPersistedPinned)
        {
            RestorePersistedPinned();
        }
    }

    public void SetPersistPinned(bool persist)
    {
        if (_persistPinned == persist) return;
        _persistPinned = persist;
        if (persist)
        {
            if (_enabled)
            {
                if (!_loadedPersistedPinned)
                    RestorePersistedPinned();
                SavePinned();
            }
        }
        else
        {
            _loadedPersistedPinned = false;
            _pinnedStore.Delete();
        }
    }

    public void Dispose()
    {
        Interlocked.Increment(ref _clipboardUpdateSeq);
        if (_hwnd != IntPtr.Zero)
        {
            if (_listening)
            {
                RemoveClipboardFormatListener(_hwnd);
                _listening = false;
            }
            _hwndSource?.RemoveHook(HwndHook);
            _hwnd = IntPtr.Zero;
        }
        _enabled = false;
    }

    private void ClearAllHistory()
    {
        var dispatcher = App.Current?.Dispatcher;
        if (dispatcher != null && !dispatcher.HasShutdownStarted)
        {
            if (dispatcher.CheckAccess()) History.Clear();
            else dispatcher.BeginInvoke(() => History.Clear());
        }
        else
        {
            History.Clear();
        }
    }

    private static bool IsExcludedFromMonitor(IDataObject data)
    {
        if (data.GetDataPresent(ClipboardPolicy.ExcludeFromMonitorProcessingFormat, false))
            return true;
        if (data.GetDataPresent(ClipboardPolicy.CanIncludeInClipboardHistoryFormat, false))
        {
            var raw = data.GetData(ClipboardPolicy.CanIncludeInClipboardHistoryFormat, false);
            if (raw is MemoryStream ms)
                return ClipboardPolicy.IsDisallowedInHistoryFlag(ms.ToArray());
            if (raw is byte[] bytes)
                return ClipboardPolicy.IsDisallowedInHistoryFlag(bytes);
            if (raw is int i && i == 0)
                return true;
        }
        return false;
    }

    private static string? TryExtractText(IDataObject data)
    {
        if (data.GetDataPresent(DataFormats.UnicodeText, true) &&
            data.GetData(DataFormats.UnicodeText, true) is string unicodeText)
            return unicodeText;
        if (data.GetDataPresent(DataFormats.Text, true) &&
            data.GetData(DataFormats.Text, true) is string ansiText)
            return ansiText;
        return null;
    }

    private IntPtr HwndHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_CLIPBOARDUPDATE && _enabled)
        {
            int seq = Interlocked.Increment(ref _clipboardUpdateSeq);
            _ = CaptureClipboardWithRetryAsync(seq);
        }
        return IntPtr.Zero;
    }

    private async Task CaptureClipboardWithRetryAsync(int seq)
    {
        for (int attempt = 0; attempt < CaptureRetryDelaysMs.Length; attempt++)
        {
            int delayMs = CaptureRetryDelaysMs[attempt];
            if (delayMs > 0)
                await Task.Delay(delayMs);

            if (!_enabled || seq != Volatile.Read(ref _clipboardUpdateSeq))
                return;

            try
            {
                IDataObject? data = System.Windows.Clipboard.GetDataObject();
                if (data == null)
                {
                    if (attempt < CaptureRetryDelaysMs.Length - 1) continue;
                    return;
                }

                if (IsExcludedFromMonitor(data)) return;

                string? text = TryExtractText(data);
                if (text != null)
                    TryAddCapturedText(text);
                return;
            }
            catch (COMException ex)
            {
                if (attempt == CaptureRetryDelaysMs.Length - 1)
                    AppLog.Warn("Clipboard", ex);
            }
            catch (Exception ex)
            {
                AppLog.Warn("Clipboard", ex);
                return;
            }
        }
    }

    private void TryAddCapturedText(string text)
    {
        if (!ClipboardPolicy.ShouldCapture(_enabled, text) || ClipboardPolicy.IsListedRepeat(text, _lastCopiedText, History.Select(x => x.Text)))
            return;

        _lastCopiedText = text;
        void Add()
        {
            if (!_enabled) return;
            // Remove duplicate if exists
            for (int i = 0; i < History.Count; i++)
            {
                if (History[i].Text.Equals(text, StringComparison.Ordinal))
                {
                    if (History[i].IsPinned) return; // keep pinned in place
                    History.RemoveAt(i);
                    break;
                }
            }

            int insertIndex = ClipboardPolicy.ComputeNewItemInsertIndex(History.Select(x => x.IsPinned).ToList());
            History.Insert(insertIndex, new ClipboardHistoryItem { Text = text });
            while (History.Count > ClipboardPolicy.MaxHistoryItems)
            {
                // Remove oldest unpinned
                int removeIdx = -1;
                for (int i = History.Count - 1; i >= 0; i--)
                {
                    if (!History[i].IsPinned) { removeIdx = i; break; }
                }
                if (removeIdx != -1) History.RemoveAt(removeIdx);
                else break;
            }
        }

        var dispatcher = App.Current?.Dispatcher;
        if (dispatcher != null && !dispatcher.HasShutdownStarted && !dispatcher.CheckAccess())
            dispatcher.BeginInvoke(Add);
        else
            Add();
    }

    public void CopyToClipboard(ClipboardHistoryItem item)
    {
        try
        {
            _lastCopiedText = item.Text;
            System.Windows.Clipboard.SetText(item.Text);
        }
        catch (Exception ex) { AppLog.Warn("Clipboard", ex); }
    }

    public void TogglePin(ClipboardHistoryItem item)
    {
        int idx = History.IndexOf(item);
        if (idx < 0)
        {
            item.IsPinned = !item.IsPinned;
            return;
        }

        int targetIdx = ClipboardPolicy.ComputeTogglePinTargetIndex(History.Select(x => x.IsPinned).ToList(), idx);
        item.IsPinned = !item.IsPinned;
        if (targetIdx >= 0 && targetIdx != idx)
            History.Move(idx, targetIdx);

        if (_persistPinned)
            SavePinned();
    }

    public bool MovePinned(ClipboardHistoryItem item, int targetIndex)
    {
        int fromIndex = History.IndexOf(item);
        if (fromIndex < 0 || !item.IsPinned) return false;

        var flags = History.Select(x => x.IsPinned).ToList();
        int pinnedCount = ClipboardPolicy.ComputeNewItemInsertIndex(flags);
        if ((uint)targetIndex >= (uint)pinnedCount || targetIndex == fromIndex) return false;

        History.Move(fromIndex, targetIndex);
        if (_persistPinned)
            SavePinned();
        return true;
    }

    public bool MovePinnedByRelativeTarget(ClipboardHistoryItem source, ClipboardHistoryItem target, bool insertAfter)
    {
        int fromIndex = History.IndexOf(source);
        int targetIndex = History.IndexOf(target);
        if (fromIndex < 0 || targetIndex < 0) return false;

        int newIndex = ClipboardPolicy.ComputePinnedReorderIndex(
            History.Select(x => x.IsPinned).ToList(),
            fromIndex,
            targetIndex,
            insertAfter);
        if (newIndex < 0) return false;

        History.Move(fromIndex, newIndex);
        if (_persistPinned)
            SavePinned();
        return true;
    }

    public void DeleteItem(ClipboardHistoryItem item)
    {
        bool wasPinned = item.IsPinned;
        if (History.Remove(item) && wasPinned && _persistPinned)
            SavePinned();
    }

    public void ClearUnpinned()
    {
        for (int i = History.Count - 1; i >= 0; i--)
        {
            if (!History[i].IsPinned) History.RemoveAt(i);
        }
    }

    private void RestorePersistedPinned()
    {
        _loadedPersistedPinned = true;
        var entries = _pinnedStore.Load();
        if (entries.Count == 0) return;

        void Apply()
        {
            int insertAt = 0;
            foreach (var entry in entries)
            {
                bool alreadyPresent = false;
                for (int i = 0; i < History.Count; i++)
                {
                    if (History[i].Text.Equals(entry.Text, StringComparison.Ordinal))
                    {
                        alreadyPresent = true;
                        break;
                    }
                }
                if (alreadyPresent) continue;

                History.Insert(insertAt, new ClipboardHistoryItem
                {
                    Id = entry.Id,
                    Text = entry.Text,
                    CopiedAt = entry.CopiedAt,
                    IsPinned = true
                });
                insertAt++;
            }
        }

        var dispatcher = App.Current?.Dispatcher;
        if (dispatcher != null && !dispatcher.HasShutdownStarted && !dispatcher.CheckAccess())
            dispatcher.BeginInvoke(Apply);
        else
            Apply();
    }

    private void SavePinned()
    {
        List<PinnedClipboardEntry> Snapshot() => History
            .Where(x => x.IsPinned)
            .Select(x => new PinnedClipboardEntry(x.Id, x.Text, x.CopiedAt))
            .ToList();

        var dispatcher = App.Current?.Dispatcher;
        if (dispatcher != null && !dispatcher.HasShutdownStarted && !dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(() => _pinnedStore.Save(Snapshot()));
            return;
        }

        _pinnedStore.Save(Snapshot());
    }
}

