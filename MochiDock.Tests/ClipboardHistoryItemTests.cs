using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;
using Xunit;

namespace MochiDock.Tests;

public class ClipboardHistoryItemTests
{
    private static DirectoryInfo FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MochiDock", "MochiDock.csproj")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!;
    }

    private sealed class PassThroughProtector : ISecretProtector
    {
        public byte[] Protect(byte[] plaintext) => plaintext;
        public byte[] Unprotect(byte[] ciphertext) => ciphertext;
    }

    [Fact]
    public void IsPinned_RaisesPropertyChanged_OnlyWhenValueChanges()
    {
        var item = new ClipboardHistoryItem { Text = "hello" };
        var changed = new List<string?>();
        item.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        item.IsPinned = false;
        Assert.Empty(changed);

        item.IsPinned = true;
        Assert.Equal(new[] { nameof(ClipboardHistoryItem.IsPinned) }, changed);

        item.IsPinned = false;
        Assert.Equal(new[] { nameof(ClipboardHistoryItem.IsPinned), nameof(ClipboardHistoryItem.IsPinned) }, changed);
    }

    [Fact]
    public void ClipboardCardView_HighlightsPinnedRowAndPinButtonBorder()
    {
        var dir = FindRepoRoot();
        string xaml = File.ReadAllText(Path.Combine(dir.FullName, "MochiDock", "Views", "Cards", "ClipboardCardView.xaml"));
        Assert.Contains("IslandSelectionFillBrush", xaml);
        Assert.Contains("IslandSelectionBorderBrush", xaml);
        Assert.Contains("Text=\"· Pinned\"", xaml);
        Assert.Contains("BoolToVisibility", xaml);
        Assert.Contains("IslandAccentFillBrush", xaml);
        Assert.Contains("Property=\"BorderThickness\" Value=\"1\"", xaml);
        Assert.Contains("DragOver=\"ItemRow_DragOver\"", xaml);
        Assert.Contains("Drop=\"ItemRow_Drop\"", xaml);
    }

    [Fact]
    public void ClipboardPolicy_KeepsPinnedGroupedAtTopAndReordersSafely()
    {
        var flags = new[] { true, true, true, false, false };

        Assert.Equal(3, ClipboardPolicy.ComputeNewItemInsertIndex(flags));
        Assert.Equal(2, ClipboardPolicy.ComputeTogglePinTargetIndex(flags, 0));
        Assert.Equal(3, ClipboardPolicy.ComputeTogglePinTargetIndex(flags, 4));
        Assert.Equal(-1, ClipboardPolicy.ComputeTogglePinTargetIndex(flags, 9));

        Assert.Equal(2, ClipboardPolicy.ComputePinnedReorderIndex(flags, fromIndex: 0, targetIndex: 2, insertAfter: true));
        Assert.Equal(1, ClipboardPolicy.ComputePinnedReorderIndex(flags, fromIndex: 0, targetIndex: 2, insertAfter: false));
        Assert.Equal(0, ClipboardPolicy.ComputePinnedReorderIndex(flags, fromIndex: 2, targetIndex: 0, insertAfter: false));
        Assert.Equal(-1, ClipboardPolicy.ComputePinnedReorderIndex(flags, fromIndex: 1, targetIndex: 1, insertAfter: false));
        Assert.Equal(-1, ClipboardPolicy.ComputePinnedReorderIndex(flags, fromIndex: 0, targetIndex: 3, insertAfter: false));
        Assert.Equal(-1, ClipboardPolicy.ComputePinnedReorderIndex(flags, fromIndex: 3, targetIndex: 0, insertAfter: false));
    }

    [Fact]
    public void PinnedClipboardStore_PreservesOrderFiltersInvalidAndDeletesWhenEmpty()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "MochiDock-PinnedClipboard-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        string path = Path.Combine(tempDir, "clipboard-pinned.dat");

        try
        {
            var store = new PinnedClipboardStore(path, new PassThroughProtector());
            Assert.Empty(store.Load());

            var t1 = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Local);
            var t2 = t1.AddMinutes(5);
            string oversized = new string('x', ClipboardPolicy.MaxTextLength + 1);
            store.Save(new[]
            {
                new PinnedClipboardEntry("id-1", "first pinned", t1),
                new PinnedClipboardEntry("", "   ", t1),
                new PinnedClipboardEntry("id-dup", "first pinned", t1),
                new PinnedClipboardEntry("id-big", oversized, t1),
                new PinnedClipboardEntry("", "second pinned", t2, "  my   address ")
            });

            Assert.True(File.Exists(path));
            var loaded = store.Load();
            Assert.Equal(2, loaded.Count);
            Assert.Equal("first pinned", loaded[0].Text);
            Assert.Equal("id-1", loaded[0].Id);
            Assert.Equal("second pinned", loaded[1].Text);
            Assert.False(string.IsNullOrWhiteSpace(loaded[1].Id));
            Assert.Equal(["", "my address"], loaded.Select(e => e.Name));
            // A file from before 0.26.0 has no names.
            File.WriteAllText(path, """[{"Id":"a","Text":"old","CopiedAt":"2026-12-02T10:00:00"}]""");
            Assert.Equal("", Assert.Single(store.Load()).Name);

            // Saving empty list deletes the backing file.
            store.Save(Array.Empty<PinnedClipboardEntry>());
            Assert.False(File.Exists(path));

            // Corrupt bytes return empty rather than throwing.
            File.WriteAllBytes(path, new byte[] { 1, 2, 3, 4 });
            Assert.Empty(store.Load());

            store.Delete();
            Assert.False(File.Exists(path));
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void PinnedClipboardPersistence_IsOptInAndCleanedOnUninstall()
    {
        var defaults = new AppSettings();
        Assert.False(defaults.PersistPinnedClipboard);

        var dir = FindRepoRoot();
        string tabsXaml = File.ReadAllText(Path.Combine(dir.FullName, "MochiDock", "Views", "Settings", "Sections", "TabsSectionView.xaml"));
        Assert.Contains("PersistPinnedClipboard", tabsXaml);

        string iss = File.ReadAllText(Path.Combine(dir.FullName, "installer", "MochiDock.iss"));
        Assert.Contains("clipboard-pinned.dat", iss);

        string service = File.ReadAllText(Path.Combine(dir.FullName, "MochiDock", "Services", "ClipboardService.cs"));
        Assert.Contains("bool? persistPinned = null", service);
        Assert.Contains("if (persistPinned.HasValue)", service);
    }

    [Fact]
    public void ClipboardHistoryItem_SupportsExpandCollapseAndFullTooltip()
    {
        var shortItem = new ClipboardHistoryItem { Text = "short text" };
        Assert.False(shortItem.CanExpand);
        Assert.Equal("short text", shortItem.TooltipText);
        Assert.Equal("Show more", shortItem.ExpandToggleLabel);

        var multiLineItem = new ClipboardHistoryItem { Text = "line 1\nline 2" };
        Assert.True(multiLineItem.CanExpand);

        string longText = new string('a', 650);
        var longItem = new ClipboardHistoryItem { Text = longText };
        Assert.True(longItem.CanExpand);
        Assert.Equal(601, longItem.TooltipText.Length);
        Assert.EndsWith("…", longItem.TooltipText);

        var changed = new List<string?>();
        longItem.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        longItem.IsExpanded = true;
        Assert.Equal("Show less", longItem.ExpandToggleLabel);
        Assert.Contains(nameof(ClipboardHistoryItem.IsExpanded), changed);
        Assert.Contains(nameof(ClipboardHistoryItem.ExpandToggleLabel), changed);
    }

    [Fact]
    public void ClipboardService_RetriesLockedClipboardWithSingleDataObjectRead()
    {
        var dir = FindRepoRoot();
        string service = File.ReadAllText(Path.Combine(dir.FullName, "MochiDock", "Services", "ClipboardService.cs"));
        Assert.Contains("CaptureClipboardWithRetryAsync", service);
        Assert.Contains("CaptureRetryDelaysMs", service);
        Assert.DoesNotContain("Clipboard.ContainsText()", service);
        Assert.DoesNotContain("Clipboard.GetText()", service);

        string xaml = File.ReadAllText(Path.Combine(dir.FullName, "MochiDock", "Views", "Cards", "ClipboardCardView.xaml"));
        Assert.Contains("ToolTip=\"{Binding TooltipText}\"", xaml);
        Assert.Contains("Click=\"ToggleExpand_Click\"", xaml);
    }

    [Fact]
    public void DockInteractionPolicy_KeepsExpandedWhileDraggingInDock()
    {
        Assert.False(DockInteractionPolicy.ShouldKeepExpanded(
            isDialogOpen: false,
            isMouseOver: false,
            hasMouseCapture: false,
            hasOpenMenu: false,
            isEditingInDock: false,
            isWindowActive: false,
            isEditableTextFocused: false,
            isDraggingInDock: false));

        Assert.True(DockInteractionPolicy.ShouldKeepExpanded(
            isDialogOpen: false,
            isMouseOver: false,
            hasMouseCapture: false,
            hasOpenMenu: false,
            isEditingInDock: false,
            isWindowActive: false,
            isEditableTextFocused: false,
            isDraggingInDock: true));

        var dir = FindRepoRoot();
        string mainWindow = File.ReadAllText(Path.Combine(dir.FullName, "MochiDock", "MainWindow.xaml.cs"));
        string cardCode = File.ReadAllText(Path.Combine(dir.FullName, "MochiDock", "Views", "Cards", "ClipboardCardView.xaml.cs"));
        Assert.Contains("isDraggingInDock: _viewModel.IsDraggingInDock", mainWindow);
        Assert.Contains("IsDraggingInDock = true", cardCode);
    }
}
