using UserControl = System.Windows.Controls.UserControl;
using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using MochiDock.Services;
using MochiDock.ViewModels;

namespace MochiDock.Views.Settings.Sections;

/// <summary>Data &amp; diagnostics: export/import/reload, files, logs and integration status. DataContext is the <see cref="MainViewModel"/>.</summary>
public partial class DataSectionView : UserControl
{
    public DataSectionView()
    {
        InitializeComponent();
        IsVisibleChanged += (s, e) => { if (IsVisible) RefreshIssueCount(); };
        Loaded += (s, e) => { RefreshIssueCount(); LoadUpdateOption(); };
    }

    private bool _loadingUpdate;

    private void LoadUpdateOption()
    {
        _loadingUpdate = true;
        try { AutoUpdateCheck.IsChecked = ViewModel?.Settings.CheckForUpdates ?? true; }
        finally { _loadingUpdate = false; }
    }

    private void AutoUpdate_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _loadingUpdate) return;
        bool on = AutoUpdateCheck.IsChecked == true;
        if (ViewModel is { } vm) vm.Updates.CheckForUpdates = on;   // through the property, so the quick settings checkbox follows
    }

    private void CheckUpdates_Click(object sender, RoutedEventArgs e) => MochiDock.Services.UiAsync.Fire(async () =>
    {
        if (ViewModel is { } vm && sender is System.Windows.Controls.Button button)
            await MochiDock.Controls.RefreshFeedback.RunAsync(button, () => vm.Updates.CheckAsync(manual: true));
    }, "DataSection");

    private void ViewRelease_Click(object sender, RoutedEventArgs e) => ViewModel?.Updates.OpenReleasePage();

    private void WhatsNew_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } vm) return;
        vm.Updates.ShowWhatsNew();
        vm.PrepareHoverExpand();
        vm.IsExpanded = true;
    }

    private void InstallUpdate_Click(object sender, RoutedEventArgs e) => MochiDock.Services.UiAsync.Fire(async () =>
    {
        if (ViewModel is { } vm) await vm.Updates.InstallAsync();
    }, "DataSection");

    private void CancelUpdate_Click(object sender, RoutedEventArgs e) => ViewModel?.Updates.CancelDownload();

    private MainViewModel? ViewModel => DataContext as MainViewModel;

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
        catch (Exception ex) { System.Windows.MessageBox.Show(ex.Message, "MochiDock settings"); }
    }

    private async void Import_Click(object sender, RoutedEventArgs e)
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
            SettingsService.CommitImport(import.Settings);
            settingsCommitted = true;
            await ViewModel.ApplyImportedSettings(import.Settings);
            if (tasks != null) TasksService.Current?.ImportTasks(tasks);
            string what = tasks == null ? "Settings imported" : $"Settings and {tasks.Count} {(tasks.Count == 1 ? "task" : "tasks")} imported";
            // A success, so a normal note, not the red error line. Passwords live in Windows-protected stores that only open on the
            // PC that saved them, so an export never carries them.
            ImportRow.Note = what + ". Passwords and the WhatsApp server login stay on the PC that exported them: enter them again in Email and WhatsApp.";
        }
        catch (Exception ex)
        {
            AppLog.Warn("Settings", ex);
            ImportRow.Validation = settingsCommitted
                ? "Settings were imported, but applying them or saving tasks failed: " + ex.Message
                : "Not imported: " + ex.Message;
        }
    }

    private async void Reload_Click(object sender, RoutedEventArgs e)
    {
        ReloadRow.Validation = "";
        if (ViewModel == null || sender is not System.Windows.Controls.Button button) return;
        try { await MochiDock.Controls.RefreshFeedback.RunAsync(button, async () => await ViewModel.ReloadSettingsAsync()); }
        catch (Exception ex)
        {
            AppLog.Warn("Settings", ex);
            ReloadRow.Validation = "Not reloaded: " + ex.Message;
        }
    }

    private void ShowSettingsFile_Click(object sender, RoutedEventArgs e) => Reveal(SettingsService.SettingsFilePath);

    private void OpenDataFolder_Click(object sender, RoutedEventArgs e) =>
        Reveal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MochiDock"));

    private void OpenLogs_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(AppLog.Directory);
            Start("explorer.exe", "\"" + AppLog.Directory + "\"");
        }
        catch (Exception ex) { AppLog.Warn("Settings", ex); }
    }

    private void ClearLogs_Click(object sender, RoutedEventArgs e)
    {
        AppLog.ClearLogs();
        RefreshIssueCount();
    }

    private void Reconnect_Click(object sender, RoutedEventArgs e) => MochiDock.Services.UiAsync.Fire(async () =>
    {
        if (ViewModel is { } vm && sender is System.Windows.Controls.Button button) await MochiDock.Controls.RefreshFeedback.RunAsync(button, vm.RetryIntegrations);
    }, "DataSection");

    private void OpenHealth_Click(object sender, RoutedEventArgs e) => App.OpenSettings(MochiDock.Core.SettingsSections.Health);

    private static void Reveal(string path)
    {
        try
        {
            if (File.Exists(path)) Start("explorer.exe", $"/select,\"{path}\"");
            else if (Directory.Exists(path)) Start("explorer.exe", "\"" + path + "\"");
        }
        catch (Exception ex) { AppLog.Warn("Settings", ex); }
    }

    private static void Start(string file, string args) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file, args) { UseShellExecute = true });
}
