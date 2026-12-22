using System.Windows;
using System.Windows.Controls;
using MochiDock.Core;
using Key = System.Windows.Input.Key;

namespace MochiDock.Views.Cards;

// The Today card's search box and the note under a task.
public partial class TodayCardView
{
    private bool _search;   // the list shows what the search box finds
    private Models.TodoTaskItem? _noteTask;

    // ---- Search -----------------------------------------------------------------------------------------------------

    private void Search_Click(object sender, RoutedEventArgs e)
    {
        if (_search) { CloseSearch(); return; }
        if (_editingTask != null) CancelEdit(rerender: false);
        _search = true;
        _week = false;
        Render();
        SearchBox.Focus();
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_search) RenderAgenda(_feed?.Events ?? Array.Empty<AgendaEvent>());
    }

    private void SearchBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { CloseSearch(); SearchButton.Focus(); e.Handled = true; }
        else if (e.Key == Key.Enter && TaskList.Items.Count > 0) { GoToDay(((AgendaRow)TaskList.Items[0]!).Day); e.Handled = true; }
    }

    private void CloseSearch(bool rerender = true)
    {
        if (!_search) return;
        _search = false;
        SearchBox.Text = "";
        if (rerender) Render();
    }

    private void GoToDay(DateTime day)
    {
        CloseSearch(rerender: false);
        _week = false;
        _selected = day;
        _month = day;
        Render();
    }

    // Events as far as the calendar links are read (about a month back and two ahead), and every task.
    private List<AgendaRow> SearchRows(IReadOnlyList<AgendaEvent> allEvents)
    {
        string query = SearchBox.Text;
        if (string.IsNullOrWhiteSpace(query)) return new();
        var today = DateTime.Today;
        var hits = allEvents.Where(e => AgendaSearch.Matches(query, e.Title, e.Place, e.CalendarName))
            .Select(e => new AgendaSearchHit<object>(e, e.Start, e.Title))
            .Concat((_owner?.Tasks ?? Enumerable.Empty<Models.TodoTaskItem>()).Where(t => AgendaSearch.Matches(query, t.Title, t.Note))
                .Select(t => new AgendaSearchHit<object>(t, t.DueTime)));

        // The rows are the ones the day itself would show, so a result looks and works the same.
        var byDay = new Dictionary<DateTime, List<AgendaRow>>();
        var rows = new List<AgendaRow>();
        DateTime? group = null;
        foreach (var hit in AgendaSearch.Order(hits, today))
        {
            var day = hit.At?.Date ?? today;
            if (!byDay.TryGetValue(day, out var dayRows)) byDay[day] = dayRows = RowsFor(day, allEvents);
            var row = dayRows.FirstOrDefault(r => ReferenceEquals(r.Event, hit.Item) || ReferenceEquals(r.Task, hit.Item));
            // A finished task without a date is on no day's list.
            if (row == null) continue;
            if (group != day) row.DayHeader = (day == today ? "TODAY · " : day < today ? "EARLIER · " : "") + DateDisplay.Full(day);
            group = day;
            rows.Add(row);
        }
        return rows;
    }

    // ---- Notes ------------------------------------------------------------------------------------------------------

    private void AddNoteItems(ItemCollection items, Style itemStyle, Models.TodoTaskItem task)
    {
        var edit = new MenuItem { Header = task.Note == null ? "Add note" : "Edit note", Style = itemStyle };
        edit.Click += (_, _) => OpenNote(task);
        items.Add(edit);
        foreach (string link in TaskNote.Links(task.Note).Take(5))
        {
            // An underscore in a menu header would be read as the access key.
            var open = new MenuItem { Header = "Open " + TaskNote.LinkName(link).Replace("_", "__"), ToolTip = link, Style = itemStyle };
            open.Click += (_, _) => Services.ShellLauncher.OpenUri(link);
            items.Add(open);
        }
    }

    private void OpenNoteLink_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string link }) Services.ShellLauncher.OpenUri(link);
    }

    private void Note_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: AgendaRow { Task: { } task } }) return;
        if (ReferenceEquals(task, _noteTask)) CloseNote(save: true);
        else OpenNote(task);
    }

    private void OpenNote(Models.TodoTaskItem task)
    {
        CloseNote(save: true);
        CancelEdit();
        HideUndo();
        _noteTask = task;
        if (_owner != null) _owner.IsEditingInDock = true;
        NoteTitle.Text = "Note · " + task.Title;
        NoteBox.Text = task.Note ?? "";
        NotePanel.Visibility = Visibility.Visible;
        TaskInputRow.Visibility = Visibility.Collapsed;
        NoteBox.Focus();
        NoteBox.CaretIndex = NoteBox.Text.Length;
    }

    private void CloseNote(bool save)
    {
        if (_noteTask is not { } task) return;
        _noteTask = null;
        if (_owner != null) _owner.IsEditingInDock = _editingTask != null;
        NotePanel.Visibility = Visibility.Collapsed;
        TaskInputRow.Visibility = Visibility.Visible;
        if (save) _owner?.SetTaskNote(task, NoteBox.Text);
    }

    private void SaveNote_Click(object sender, RoutedEventArgs e) => CloseNote(save: true);
    private void CancelNote_Click(object sender, RoutedEventArgs e) => CloseNote(save: false);

    private void NoteBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape) CloseNote(save: false);
        else if (e.Key == Key.Enter && System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control) CloseNote(save: true);
        else return;
        e.Handled = true;
    }
}
