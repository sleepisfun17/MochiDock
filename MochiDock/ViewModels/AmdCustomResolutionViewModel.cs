using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using MochiDock.Core;
using MochiDock.Services;

namespace MochiDock.ViewModels;

/// <summary>
/// ViewModel for managing AMD <c>DALNonStandardModesBCD1</c> GPU-scaled custom resolutions
/// inside the Gaming &amp; Display settings section.
/// </summary>
public sealed class AmdCustomResolutionViewModel : INotifyPropertyChanged
{
    private readonly AmdCustomResolutionService _service;

    private bool _isAdapterFound;
    private string _adapterName = "Scanning…";
    private string _registryPath = "—";
    private string _subkeyName = "";
    private bool _hasBackup;
    private bool _hasPendingChanges;
    private bool _isBusy;
    private bool _restartRequired;
    private string _statusMessage = "";
    private bool _isStatusError;
    private AmdCustomResolutionEntry? _selectedEntry;
    private string _widthInput = "2304";
    private string _heightInput = "1440";
    private string _refreshRateInput = "0";

    public AmdCustomResolutionViewModel() : this(new AmdCustomResolutionService()) { }

    public AmdCustomResolutionViewModel(AmdCustomResolutionService service)
    {
        _service = service;
        Entries = new ObservableCollection<AmdCustomResolutionEntry>();
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action? DriverRestarted;

    public ObservableCollection<AmdCustomResolutionEntry> Entries { get; }

    public bool IsAdapterFound
    {
        get => _isAdapterFound;
        private set => SetField(ref _isAdapterFound, value);
    }

    public string AdapterName
    {
        get => _adapterName;
        private set => SetField(ref _adapterName, value);
    }

    public string RegistryPath
    {
        get => _registryPath;
        private set => SetField(ref _registryPath, value);
    }

    public bool HasBackup
    {
        get => _hasBackup;
        private set => SetField(ref _hasBackup, value);
    }

    public bool HasPendingChanges
    {
        get => _hasPendingChanges;
        private set => SetField(ref _hasPendingChanges, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set => SetField(ref _isBusy, value);
    }

    public bool RestartRequired
    {
        get => _restartRequired;
        private set => SetField(ref _restartRequired, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetField(ref _statusMessage, value);
    }

    public bool IsStatusError
    {
        get => _isStatusError;
        private set => SetField(ref _isStatusError, value);
    }

    public AmdCustomResolutionEntry? SelectedEntry
    {
        get => _selectedEntry;
        set
        {
            if (SetField(ref _selectedEntry, value))
                OnPropertyChanged(nameof(CanDeleteSelected));
        }
    }

    public bool CanDeleteSelected => SelectedEntry != null && !IsBusy;

    public string WidthInput
    {
        get => _widthInput;
        set => SetField(ref _widthInput, value);
    }

    public string HeightInput
    {
        get => _heightInput;
        set => SetField(ref _heightInput, value);
    }

    public string RefreshRateInput
    {
        get => _refreshRateInput;
        set => SetField(ref _refreshRateInput, value);
    }

    public void Refresh()
    {
        var adapter = _service.DetectAdapter();
        Entries.Clear();
        HasPendingChanges = false;
        RestartRequired = false;

        if (adapter == null)
        {
            IsAdapterFound = false;
            AdapterName = "No AMD Radeon display adapter detected";
            RegistryPath = "—";
            _subkeyName = "";
            HasBackup = false;
            OnPropertyChanged(nameof(CanDeleteSelected));
            return;
        }

        IsAdapterFound = true;
        AdapterName = adapter.AdapterName;
        RegistryPath = adapter.RegistryPath;
        _subkeyName = adapter.SubkeyName;
        HasBackup = adapter.HasBackup;

        foreach (var entry in adapter.Entries)
            Entries.Add(entry);

        SelectedEntry = Entries.FirstOrDefault();
        OnPropertyChanged(nameof(CanDeleteSelected));
    }

    public bool AddFromInputs()
    {
        if (!int.TryParse((WidthInput ?? "").Trim(), out int width))
        {
            SetStatus("Enter a valid integer width (640–7680).", isError: true);
            return false;
        }

        if (!int.TryParse((HeightInput ?? "").Trim(), out int height))
        {
            SetStatus("Enter a valid integer height (480–4320).", isError: true);
            return false;
        }

        string rawRefresh = (RefreshRateInput ?? "").Trim();
        int refresh = 0;
        if (rawRefresh.Length > 0 && !int.TryParse(rawRefresh, out refresh))
        {
            SetStatus("Enter 0 for All Supported Hz, or a refresh rate (24–1000).", isError: true);
            return false;
        }

        return TryAdd(width, height, refresh);
    }

    public bool AddPreset(AmdCustomResolutionEntry preset) =>
        TryAdd(preset.Width, preset.Height, preset.RefreshRate);

    public bool TryAdd(int width, int height, int refreshRate = 0)
    {
        if (!AmdCustomResolutionCodec.IsValid(width, height, refreshRate, out string? error))
        {
            SetStatus(error ?? "Invalid resolution.", isError: true);
            return false;
        }

        var candidate = new AmdCustomResolutionEntry(width, height, refreshRate);
        if (AmdCustomResolutionCodec.IsDuplicate(Entries, candidate))
        {
            SetStatus($"{candidate.Summary} is already in the list.", isError: true);
            return false;
        }

        Entries.Add(candidate);
        SelectedEntry = candidate;
        HasPendingChanges = true;
        SetStatus($"Added {candidate.Summary}. Click Apply & Restart GPU Driver to activate.", isError: false);
        return true;
    }

    public void DeleteSelected()
    {
        if (SelectedEntry == null) return;
        var removed = SelectedEntry;
        Entries.Remove(removed);
        SelectedEntry = Entries.FirstOrDefault();
        HasPendingChanges = true;
        SetStatus($"Removed {removed.Summary} from list. Click Apply & Restart GPU Driver to save.", isError: false);
    }

    public async Task ApplyAndRestartAsync()
    {
        if (!IsAdapterFound || string.IsNullOrWhiteSpace(_subkeyName) || IsBusy) return;

        IsBusy = true;
        OnPropertyChanged(nameof(CanDeleteSelected));
        SetStatus("Writing registry and restarting AMD display driver…", isError: false);
        try
        {
            var snapshot = Entries.ToList();
            var result = await _service.ApplyEntriesAsync(_subkeyName, snapshot);
            RestartRequired = result.RestartRequired;
            SetStatus(result.Message, isError: !result.Success);
            if (result.Success)
            {
                HasPendingChanges = false;
                HasBackup = _service.HasBackup(_subkeyName);
                DriverRestarted?.Invoke();
            }
        }
        finally
        {
            IsBusy = false;
            OnPropertyChanged(nameof(CanDeleteSelected));
        }
    }

    public async Task RestoreBackupAsync()
    {
        if (!IsAdapterFound || string.IsNullOrWhiteSpace(_subkeyName) || IsBusy) return;

        IsBusy = true;
        OnPropertyChanged(nameof(CanDeleteSelected));
        SetStatus("Restoring stock driver defaults and restarting AMD display driver…", isError: false);
        try
        {
            var result = await _service.RestoreBackupAsync(_subkeyName);
            RestartRequired = result.RestartRequired;
            SetStatus(result.Message, isError: !result.Success);
            if (result.Success)
            {
                Refresh();
                SetStatus(result.Message, isError: false);
                RestartRequired = result.RestartRequired;
                DriverRestarted?.Invoke();
            }
        }
        finally
        {
            IsBusy = false;
            OnPropertyChanged(nameof(CanDeleteSelected));
        }
    }

    private void SetStatus(string message, bool isError)
    {
        StatusMessage = message;
        IsStatusError = isError;
    }

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
