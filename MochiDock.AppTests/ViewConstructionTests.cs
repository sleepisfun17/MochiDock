using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using MochiDock.Core;
using MochiDock.Services;

namespace MochiDock.AppTests;

/// <summary>
/// Every card and settings section builds from its XAML in both a dark and the light theme: a missing style or resource key,
/// or a constructor that needs a running app, fails here instead of when the user first opens the view.
/// </summary>
[Collection(WpfCollection.Name)]
public sealed class ViewConstructionTests(WpfFixture wpf)
{
    public static TheoryData<string> Views()
    {
        var data = new TheoryData<string>();
        foreach (var type in typeof(ThemeService).Assembly.GetTypes()
                     .Where(t => t is { IsAbstract: false, IsPublic: true } && typeof(UserControl).IsAssignableFrom(t)
                                 && (t.Namespace == "MochiDock.Views.Cards" || t.Namespace == "MochiDock.Views.Settings.Sections")
                                 && t.GetConstructor(Type.EmptyTypes) != null)
                     .OrderBy(t => t.FullName))
            data.Add(type.FullName!);
        return data;
    }

    [Theory]
    [MemberData(nameof(Views))]
    public void BuildsInBothThemes(string typeName) => wpf.Run(() =>
    {
        AppResources.Load();
        var type = typeof(ThemeService).Assembly.GetType(typeName, throwOnError: true)!;
        foreach (string theme in new[] { ThemePolicy.Matcha, ThemePolicy.Default })
        {
            ThemeService.ApplyTheme(new Window(), theme);
            object view;
            try { view = Activator.CreateInstance(type)!; }
            catch (TargetInvocationException ex) { throw new Xunit.Sdk.XunitException($"{type.Name} failed in {theme}: {ex.InnerException}"); }
            var element = (FrameworkElement)view;
            element.Measure(new Size(620, 900));
            element.Arrange(new Rect(0, 0, 620, 900));
        }
    });

    [Fact]
    public void FindsTheViews() => Assert.True(Views().Count >= 25, $"Only {Views().Count} views found");
}
