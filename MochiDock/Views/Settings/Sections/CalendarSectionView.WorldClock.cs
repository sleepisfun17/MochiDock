using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using MochiDock.Core;
using Button = System.Windows.Controls.Button;
using Key = System.Windows.Input.Key;
using TextBox = System.Windows.Controls.TextBox;

namespace MochiDock.Views.Settings.Sections;

// Settings > Calendar > Other cities: the world clock's list.
public partial class CalendarSectionView
{
    private IReadOnlyList<WorldClockCity>? _shownCities;

    private void LoadWorldClock()
    {
        var cities = ViewModel?.WorldClockCities ?? [];
        // Other settings also bring us here: a name that is being typed stays.
        if (_shownCities?.SequenceEqual(cities) != true) ShowCities(cities);
    }

    private void ShowCities(IReadOnlyList<WorldClockCity> cities)
    {
        _shownCities = cities.ToList();
        WorldCitiesPanel.Children.Clear();
        for (int i = 0; i < cities.Count; i++) WorldCitiesPanel.Children.Add(CityRow(cities[i], i, cities.Count));
        WorldCitiesEmptyText.Visibility = cities.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        CitySearchBox.IsEnabled = cities.Count < WorldClock.MaxCities;
        ShowFoundCities();
    }

    private static string Place(string city) => SecondClock.CountryOf(city) is { Length: > 0 } country && country != city ? $"{city}, {country}" : city;

    private Grid CityRow(WorldClockCity city, int index, int count)
    {
        var row = new Grid { Margin = new Thickness(0, index == 0 ? 0 : 6, 0, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition());
        for (int i = 0; i < 4; i++) row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var place = new TextBlock { Text = Place(city.City), ToolTip = Place(city.City), Style = (Style)FindResource("CardCaptionText"), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(place);

        var name = new TextBox { Text = city.Label, Width = 96, MaxLength = WorldClock.MaxLabel, Style = (Style)FindResource("ModernDarkTextBox"), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        Controls.TextBoxHint.SetText(name, "Own name");
        AutomationProperties.SetName(name, $"Your name for {city.City}");
        void Commit() => ViewModel?.ChangeWorldClockCities(list => WorldClock.Rename(list, city.City, name.Text));
        name.LostKeyboardFocus += (_, _) => Commit();
        name.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Commit(); e.Handled = true; } };
        Grid.SetColumn(name, 1);
        row.Children.Add(name);

        void Add(string content, string tip, int column, bool enabled, Func<IReadOnlyList<WorldClockCity>, List<WorldClockCity>> change)
        {
            var button = new Button { Content = content, ToolTip = tip, IsEnabled = enabled, Style = (Style)FindResource("ActionButton"), Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(4, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(button, $"{tip}: {city.Name}");
            button.Click += (_, _) => { ViewModel?.ChangeWorldClockCities(change); LoadWorldClock(); };
            Grid.SetColumn(button, column);
            row.Children.Add(button);
        }
        Add("↑", "Move up", 2, index > 0, list => WorldClock.Move(list, city.City, -1));
        Add("↓", "Move down", 3, index < count - 1, list => WorldClock.Move(list, city.City, 1));
        Add("×", "Remove", 4, true, list => WorldClock.Remove(list, city.City));
        return row;
    }

    private void CitySearch_Changed(object sender, TextChangedEventArgs e) => ShowFoundCities();

    private void CitySearch_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        if (WorldClock.Find(CitySearchBox.Text, _shownCities ?? []) is [var first, ..]) AddCity(first);
        e.Handled = true;
    }

    private void ShowFoundCities()
    {
        CityResultsPanel.Children.Clear();
        bool full = !CitySearchBox.IsEnabled;
        var found = full ? [] : WorldClock.Find(CitySearchBox.Text, _shownCities ?? []);
        foreach (string city in found)
        {
            var button = new Button { Content = Place(city), Style = (Style)FindResource("ActionButton"), HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch, HorizontalContentAlignment = System.Windows.HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0) };
            AutomationProperties.SetName(button, $"Add {Place(city)}");
            button.Click += (_, _) => AddCity(city);
            CityResultsPanel.Children.Add(button);
        }
        CitySearchHint.Text = full ? $"That is the most, {WorldClock.MaxCities} cities. Remove one to add another."
            : found.Count == 0 && CitySearchBox.Text.Trim().Length > 0 ? "Not in the list. Try a bigger city in the same time zone." : "";
        CitySearchHint.Visibility = CitySearchHint.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void AddCity(string city)
    {
        ViewModel?.ChangeWorldClockCities(list => WorldClock.Add(list, city));
        CitySearchBox.Text = "";
        LoadWorldClock();
        CitySearchBox.Focus();
    }
}
