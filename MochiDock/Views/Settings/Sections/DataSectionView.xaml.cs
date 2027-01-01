using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using MochiDock.Services;
using MochiDock.ViewModels;

namespace MochiDock.Views.Settings.Sections;

/// <summary>Updates and data: the update check, export, import and reload, the settings file and data folder, and the logs.</summary>
public partial class DataSectionView : SettingsSectionBase
{
    public DataSectionView()
    {
        InitializeComponent();
        StartLink();
    }

    // Reloaded on show and after any settings change (an import or reload included), so the checkbox never shows an old value.
    protected override void LoadFromSettings()
    {
        AutoUpdateCheck.IsChecked = ViewModel?.Settings.CheckForUpdates ?? true;
        DashboardPipeCheck.IsChecked = ViewModel?.Settings.EnableDashboardPipe ?? false;
        RefreshIssueCount();
        RefreshBackups();
        ShowLink();
    }

    private void RefreshBackups()
    {
        string? chosen = (BackupCombo.SelectedItem as BackupCopy)?.Path;
        var copies = BackupRestore.List(AppDataPaths.Roaming);
        BackupCombo.ItemsSource = copies;
        BackupCombo.SelectedItem = copies.FirstOrDefault(c => c.Path == chosen) ?? (copies.Count > 0 ? copies[0] : null);
        RestoreBtn.IsEnabled = BackupCombo.IsEnabled = copies.Count > 0;
    }

    private void Restore_Click(object sender, RoutedEventArgs e) => MochiDock.Services.UiAsync.Fire(async () =>
    {
        RestoreRow.Validation = "";
        RestoreRow.Note = "";
        if (ViewModel is not { } vm || BackupCombo.SelectedItem is not BackupCopy copy) return;
        if (!MochiDock.Views.MochiDialog.Confirm(new MochiDock.Views.DialogSpec($"Restore this copy?\n{copy.Name}",
                (copy.IsTasks ? "Your whole task list is replaced by the one in this copy." : "All settings go back to the ones in this copy.")
                    + (copy.IsTasks ? vm.TasksAreLinked ? " This also changes the tasks on your linked PCs." : "" : vm.SettingsAreLinked ? " The groups you share also change on your linked PCs." : ""),
                ConfirmText: "Restore", DefaultCancel: true), Window.GetWindow(this))) return;
        RestoreBtn.IsEnabled = false;
        try
        {
            if (copy.IsTasks)
            {
                int count = await vm.RestoreTasksAsync(copy);
                RestoreRow.Note = count == 1 ? "1 task restored." : $"{count} tasks restored.";
            }
            else
            {
                await vm.ApplyImportedSettings(BackupRestore.RestoreSettings(copy));
                RestoreRow.Note = "Settings restored.";
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("Backup", ex);
            RestoreRow.Validation = "Not restored: " + ex.Message;
        }
        RefreshBackups();
    }, "DataSection");

    // DashboardBridge follows SettingsChanged, so the pipe opens or closes as soon as this is saved.
    private void DashboardPipe_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || Loading) return;
        bool on = DashboardPipeCheck.IsChecked == true;
        ViewModel?.UpdateSettings(x => x.EnableDashboardPipe = on);
    }

    private void AutoUpdate_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || Loading) return;
        bool on = AutoUpdateCheck.IsChecked == true;
        if (ViewModel is { } vm) vm.Updates.CheckForUpdates = on;
    }

    private void CheckUpdates_Click(object sender, RoutedEventArgs e) => MochiDock.Services.UiAsync.Fire(async () =>
    {
        if (ViewModel is { } vm && sender is System.Windows.Controls.Button button)
            await MochiDock.Controls.RefreshFeedback.RunAsync(button, () => vm.Updates.CheckAsync(manual: true));
    }, "DataSection");

    private void ViewRelease_Click(object sender, RoutedEventArgs e) => ViewModel?.Updates.OpenReleasePage();

    private void WhatsNew_Click(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is AdvancedSettingsWindow window) window.NavigateTo(MochiDock.Core.SettingsSections.WhatsNew);
    }

    private void InstallUpdate_Click(object sender, RoutedEventArgs e) => MochiDock.Services.UiAsync.Fire(async () =>
    {
        if (ViewModel is { } vm) await vm.Updates.InstallAsync();
    }, "DataSection");

    private void CancelUpdate_Click(object sender, RoutedEventArgs e) => ViewModel?.Updates.CancelDownload();

    private void RefreshIssueCount()
    {
        int count = AppLog.WarningCount;
        IssueCountText.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
        IssueCountText.Text = count == 1 ? "1 issue logged" : $"{count} issues logged";
    }

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "MochiDock settings (*.json)|*.json", FileName = "MochiDock-settings.json" };
        if (dialog.ShowDialog() != true) return;
        try { SettingsService.Export(dialog.FileName, TasksService.Current?.ExportTasks() ?? new System.Text.Json.Nodes.JsonArray()); }
        catch (Exception ex) { MochiDock.Views.MochiDialog.Notify("MochiDock settings", ex.Message, Window.GetWindow(this)); }
    }

    private void Import_Click(object sender, RoutedEventArgs e) => MochiDock.Services.UiAsync.Fire(async () =>
    {
        ImportRow.Validation = "";
        ImportRow.Note = "";
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "MochiDock settings (*.json)|*.json" };
        if (dialog.ShowDialog() != true || ViewModel == null) return;
        bool settingsCommitted = false;
        try
        {
            // Read and check everything in the file first, so a bad task list leaves the settings untouched too.
            var import = SettingsService.ReadImport(dialog.FileName);
            var tasks = import.Tasks is { } list ? TasksService.ParseTasks(list) : null;
            var signInAgain = SettingsService.CommitImport(import);
            settingsCommitted = true;
            await ViewModel.ApplyImportedSettings(import.Settings);
            if (tasks != null) TasksService.Current?.ImportTasks(tasks);
            string what = tasks == null ? "Settings imported" : $"Settings and {tasks.Count} {(tasks.Count == 1 ? "task" : "tasks")} imported";
            // A success, so a normal note, not the red error line. Passwords live in Windows-protected stores that only open on the
            // PC that saved them, so an export never carries them.
            ImportRow.Note = what + "."
                + (import.HasTaskbar ? "" : " This file was made before 0.27.1 and has no taskbar settings, so your taskbar stays as it is.")
                + (import.FromThisPc ? "" : " This PC keeps its own monitors, positions, ports and folders.")
                + (signInAgain.Count == 0 ? "" : $" The file changes the server for {string.Join(", ", signInAgain)}, so the saved password was removed. Check the server, then enter the password again.")
                + " Passwords, calendar links and the privacy screen PIN are never in the file: if they are missing here, enter them again.";
        }
        catch (Exception ex)
        {
            AppLog.Warn("Settings", ex);
            ImportRow.Validation = settingsCommitted
                ? "Settings were imported, but applying them or saving tasks failed: " + ex.Message
                : "Not imported: " + ex.Message;
        }
    }, "DataSection");

    private void Reload_Click(object sender, RoutedEventArgs e) => MochiDock.Services.UiAsync.Fire(async () =>
    {
        ReloadRow.Validation = "";
        if (ViewModel == null || sender is not System.Windows.Controls.Button button) return;
        await MochiDock.Controls.RefreshFeedback.RunAsync(
            button,
            async () => await ViewModel.ReloadSettingsAsync(),
            onError: ex => ReloadRow.Validation = "Not reloaded: " + ex.Message);
    }, "DataSection");

    private void ShowSettingsFile_Click(object sender, RoutedEventArgs e) => Reveal(SettingsService.SettingsFilePath);

    private void ResetUsage_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel?.NetworkUsage is not { } usage) return;
        if (!MochiDock.Views.MochiDialog.Confirm(new MochiDock.Views.DialogSpec("Reset network usage totals?",
                "Today, Month, Year and All time go back to zero. This cannot be undone.",
                ConfirmText: "Reset totals", DefaultCancel: true), Window.GetWindow(this))) return;
        usage.Clear();
        UsageRow.Validation = "";
        UsageRow.Note = "Usage totals reset.";
    }
    private void OpenDataFolder_Click(object sender, RoutedEventArgs e) =>
        Reveal(MochiDock.Services.AppDataPaths.Local);

    private void OpenLogs_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(AppLog.Directory);
            MochiDock.Services.ShellLauncher.OpenFolder(AppLog.Directory);
        }
        catch (Exception ex) { AppLog.Warn("Settings", ex); }
    }

    private void ClearLogs_Click(object sender, RoutedEventArgs e)
    {
        AppLog.ClearLogs();
        RefreshIssueCount();
    }

    private static void Reveal(string path)
    {
        try
        {
            MochiDock.Services.ShellLauncher.Reveal(path);
        }
        catch (Exception ex) { AppLog.Warn("Settings", ex); }
    }

}
