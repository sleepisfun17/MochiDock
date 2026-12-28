using MochiDock.Core;

namespace MochiDock.ViewModels;

// The World clock page of the Today card (Settings > Calendar > Other cities).
public partial class MainViewModel
{
    public bool EnableWorldClock
    {
        get => _settings.EnableWorldClock;
        set { if (_settings.EnableWorldClock == value) return; UpdateSettings(x => x.EnableWorldClock = value); OnPropertyChanged(); }
    }

    public IReadOnlyList<WorldClockCity> WorldClockCities => _settings.WorldClockCities;

    /// <summary>Takes a list made by one of the <see cref="WorldClock"/> changes.</summary>
    public void ChangeWorldClockCities(Func<IReadOnlyList<WorldClockCity>, List<WorldClockCity>> change)
    {
        var cities = WorldClock.Clean(change(_settings.WorldClockCities));
        if (cities.SequenceEqual(_settings.WorldClockCities)) return;
        UpdateSettings(x => x.WorldClockCities = cities);
        OnPropertyChanged(nameof(WorldClockCities));
    }
}
