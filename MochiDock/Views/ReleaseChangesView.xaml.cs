using System.Windows;
using MochiDock.Core;

namespace MochiDock.Views;

/// <summary>The changes of one release, grouped under Added, Changed and Fixed.</summary>
public partial class ReleaseChangesView : System.Windows.Controls.UserControl
{
    public static readonly DependencyProperty GroupsProperty = DependencyProperty.Register(
        nameof(Groups), typeof(IReadOnlyList<ReleaseChangeGroup>), typeof(ReleaseChangesView),
        new PropertyMetadata(null, (d, e) => ((ReleaseChangesView)d).GroupList.ItemsSource = (IReadOnlyList<ReleaseChangeGroup>?)e.NewValue));

    public ReleaseChangesView() => InitializeComponent();

    public IReadOnlyList<ReleaseChangeGroup>? Groups
    {
        get => (IReadOnlyList<ReleaseChangeGroup>?)GetValue(GroupsProperty);
        set => SetValue(GroupsProperty, value);
    }
}
