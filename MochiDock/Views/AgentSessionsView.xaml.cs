using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using MochiDock.Core;
using MochiDock.Services;
using MochiDock.ViewModels;

namespace MochiDock.Views;

/// <summary>The list of running AI agent sessions: under the logos in the capsule and at the top of the AI usage card. Hidden while there are none.</summary>
public partial class AgentSessionsView : System.Windows.Controls.UserControl
{
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private MainViewModel? _model;

    public AgentSessionsView()
    {
        InitializeComponent();
        Visibility = Visibility.Collapsed;
        _clock.Tick += (_, _) => Tick();
        Loaded += (_, _) => Attach(DataContext as MainViewModel);
        Unloaded += (_, _) => Attach(null);
        DataContextChanged += (_, _) => { if (IsLoaded) Attach(DataContext as MainViewModel); };
        IsVisibleChanged += (_, _) => UpdateClock();
    }

    /// <summary>A session's window came to the front.</summary>
    public event Action? SessionOpened;

    private void Attach(MainViewModel? model)
    {
        if (!ReferenceEquals(_model, model))
        {
            if (_model != null) _model.PropertyChanged -= Model_PropertyChanged;
            _model = model;
            if (_model != null) _model.PropertyChanged += Model_PropertyChanged;
        }
        ShowSessions(_model?.AgentSessions ?? []);
        UpdateClock();
    }

    private void Model_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.AgentSessions)) ShowSessions(_model?.AgentSessions ?? []);
    }

    internal void ShowSessions(IReadOnlyList<AiAgentSession> sessions)
    {
        var now = DateTimeOffset.UtcNow;
        var rows = Rows.Items.OfType<AgentSessionRow>().ToList();
        // The same sessions in another step: the rows stay, so a click or the keyboard focus on one is not lost.
        if (rows.Count > 0 && rows.Select(r => r.Session.SessionId).SequenceEqual(sessions.Select(s => s.SessionId)))
        {
            for (int i = 0; i < rows.Count; i++) rows[i].Show(sessions[i], now);
            return;
        }
        Rows.ItemsSource = sessions.Select(s => new AgentSessionRow(s, now)).ToList();
        Visibility = sessions.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateClock()
    {
        _clock.IsEnabled = IsLoaded && IsVisible;
        if (_clock.IsEnabled) Tick();
    }

    private void Tick()
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var row in Rows.Items.OfType<AgentSessionRow>()) row.Update(now);
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not FrameworkElement { DataContext: AgentSessionRow row }) return;
        UiAsync.Fire(async () =>
        {
            if (await AgentWindowFocus.ShowAsync(row.Session)) SessionOpened?.Invoke();
            else row.Detail = "Its window was not found";
        }, "AgentSessions");
    }

    private void Dismiss_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is FrameworkElement { DataContext: AgentSessionRow row }) _model?.DismissAgentSession(row.Session);
    }
}

/// <summary>One line of the list.</summary>
public sealed class AgentSessionRow : INotifyPropertyChanged
{
    private string _detail, _elapsed = "";
    private bool _canDismiss;

    public AgentSessionRow(AiAgentSession session, DateTimeOffset now)
    {
        Session = session;
        _detail = AgentsBubble.Subject(session);
        Update(now);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public AiAgentSession Session { get; private set; }
    public IReadOnlyList<string> ProviderIds => [Session.ProviderId];
    public string Name => Session.ProviderName;
    public string Badge => AgentsBubble.Badge(Session);
    public bool IsWaiting => Session.State == AiAgentState.WaitingForInput;
    public string AccessibleName => $"{Name}, {Badge}, {AgentsBubble.Subject(Session)}: show its window";
    public string DismissName => $"Dismiss {Name}";
    public string Detail { get => _detail; set { _detail = value; Changed(nameof(Detail)); } }
    public string Elapsed => _elapsed;
    public bool CanDismiss => _canDismiss;

    /// <summary>The same session, a moment later.</summary>
    public void Show(AiAgentSession session, DateTimeOffset now)
    {
        var before = Session;
        Session = session;
        if (AgentsBubble.Subject(before) != AgentsBubble.Subject(session)) Detail = AgentsBubble.Subject(session);
        if (before.State != session.State || before.Step != session.Step)
            foreach (string name in new[] { nameof(Badge), nameof(IsWaiting), nameof(AccessibleName) }) Changed(name);
        Update(now);
    }

    public void Update(DateTimeOffset now)
    {
        string elapsed = AgentsBubble.Elapsed(Session, now);
        if (elapsed != _elapsed) { _elapsed = elapsed; Changed(nameof(Elapsed)); }
        bool canDismiss = AgentsBubble.CanDismiss(Session, now);
        if (canDismiss != _canDismiss) { _canDismiss = canDismiss; Changed(nameof(CanDismiss)); }
    }

    private void Changed(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
