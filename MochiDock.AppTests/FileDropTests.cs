using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;
using MochiDock.ViewModels;
using MochiDock.Views.Cards;

namespace MochiDock.AppTests;

/// <summary>Files put on the shelf. A real drag from File Explorer into an elevated MochiDock can only be checked by hand.</summary>
[Collection(WpfCollection.Name)]
public sealed class FileDropTests(WpfFixture wpf)
{
    [DllImport("user32.dll")] private static extern IntPtr SendMessageW(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern IntPtr GetWindowLongPtrW(IntPtr hwnd, int index);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalAlloc(uint flags, UIntPtr size);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalLock(IntPtr memory);
    [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(IntPtr memory);

    [Fact]
    public void TheLayerTakesTheFilesWindowsHandsOver() => wpf.Run(() =>
    {
        using var layer = new FileDropLayer(IntPtr.Zero);
        Assert.NotEqual(0, GetWindowLongPtrW(layer.Handle, -20).ToInt64() & 0x10);   // WS_EX_ACCEPTFILES
        IReadOnlyList<string>? got = null;
        layer.FilesDropped += f => got = f;
        layer.Show(-9000, -9000, 20, 20);

        string[] files = [@"C:\Photos\休日 1.jpg", @"C:\" + new string('a', 300) + ".txt"];
        byte[] names = Encoding.Unicode.GetBytes(string.Join('\0', files) + "\0\0");
        IntPtr drop = GlobalAlloc(0x42, (UIntPtr)(uint)(20 + names.Length)), at = GlobalLock(drop);   // DROPFILES: offset, point, non-client, wide
        Marshal.WriteInt32(at, 20);
        Marshal.WriteInt32(at, 16, 1);
        Marshal.Copy(names, 0, at + 20, names.Length);
        GlobalUnlock(drop);
        SendMessageW(layer.Handle, 0x0233, drop, IntPtr.Zero);   // the layer frees it

        Assert.Equal(files, got);
        Assert.False(layer.IsShown);
    });

    [Fact]
    public void ADragThatWindowsRefusesIsNotAnError()
    {
        Assert.Null(SafeDrag.Run(() => throw new COMException("A drag operation is already in progress", unchecked((int)0x80004005))));
        Assert.Equal(DragDropEffects.Copy, SafeDrag.Run(() => DragDropEffects.Copy));
        // Every drag of the app is started that way.
        var direct = Directory.GetFiles(Path.Combine(AppResources.RepoRoot, "MochiDock"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar) && File.ReadAllText(f).Contains(".DoDragDrop(")).Select(Path.GetFileName);
        Assert.Equal(["SafeDrag.cs"], direct);
    }

    [Theory, InlineData(ThemePolicy.Default), InlineData(ThemePolicy.Matcha)]
    public void FilesAreAddedFoldersAreExplained(string theme) => wpf.Run(() =>
    {
        AppResources.Load();
        ThemeService.ApplyTheme(new Window(), theme);
        string folder = Path.Combine(TestDataIsolation.Root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, "Invoice.pdf");
        File.WriteAllText(file, "x");
        var model = (MainViewModel)RuntimeHelpers.GetUninitializedObject(typeof(MainViewModel));
        void Set(string field, object value) => typeof(MainViewModel).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(model, value);
        Set("_fileShelfService", new FileShelfService());
        Set("_settings", new AppSettings());

        var card = new FileShelfCardView { DataContext = model };
        CardPicture.Render(card, 410 - 36, "drop-empty-" + theme);
        model.AddShelfFiles([file, folder]);
        Assert.Equal(file, Assert.Single(model.ShelfFiles).FilePath);
        CardPicture.Render(card, 410 - 36, "drop-folder-" + theme);
        var notice = CardPicture.Descendants(card).OfType<TextBlock>().Single(t => t.Text == "Folders cannot be added");
        var add = CardPicture.Descendants(card).OfType<Button>().Single(b => Equals(b.Content, "Add files"));
        Assert.True(notice.TranslatePoint(new Point(notice.ActualWidth, 0), card).X <= add.TranslatePoint(new Point(), card).X);   // they do not overlap
        model.AddShelfFiles([file]);
        Assert.Single(model.ShelfFiles);
        Assert.Equal("", model.ShelfNotice);

        model.IsFileDragOver = true;
        CardPicture.Render(card, 410 - 36, "drop-over-" + theme);
        Assert.Contains(CardPicture.Descendants(card).OfType<TextBlock>(), t => t.Text == "Drop to add to the shelf" && t.ActualWidth > 0);
    });
}
