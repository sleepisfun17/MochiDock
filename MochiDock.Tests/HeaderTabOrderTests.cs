using System.Text.Json.Nodes;
using System.Xml.Linq;
using MochiDock.Core;

namespace MochiDock.Tests;

public class HeaderTabOrderTests
{
    private static readonly XNamespace W = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";
    private static readonly XNamespace C = "clr-namespace:MochiDock.Controls";

    [Fact]
    public void NormalizeOrder_NullOrEmpty_ReturnsDefaultOrder()
    {
        Assert.Equal(HeaderTabOrder.DefaultOrder, HeaderTabOrder.NormalizeOrder((IEnumerable<string>?)null));
        Assert.Equal(HeaderTabOrder.DefaultOrder, HeaderTabOrder.NormalizeOrder(Array.Empty<string>()));
        Assert.Equal(HeaderTabOrder.DefaultOrder, HeaderTabOrder.NormalizeOrder((IEnumerable<HeaderTabId>?)null));
    }

    [Fact]
    public void NormalizeOrder_DeduplicatesInvalidAndAppendsMissingInDefaultOrder()
    {
        var input = new[] { "FxRates", "weather", "BogusTab", "Weather", "File shelf", "ai usage", "" };
        var result = HeaderTabOrder.NormalizeOrder(input);

        Assert.Equal(HeaderTabOrder.DefaultOrder.Count, result.Count);
        Assert.Equal(HeaderTabId.FxRates, result[0]);
        Assert.Equal(HeaderTabId.Weather, result[1]);
        Assert.Equal(HeaderTabId.FileShelf, result[2]);
        Assert.Equal(HeaderTabId.AiUsage, result[3]);
        Assert.Equal(HeaderTabId.Stats, result[4]);
        Assert.Equal(HeaderTabOrder.DefaultOrder.Count, result.Distinct().Count());
    }

    [Theory]
    [InlineData("FileShelf", HeaderTabId.FileShelf)]
    [InlineData("File shelf", HeaderTabId.FileShelf)]
    [InlineData("AI usage", HeaderTabId.AiUsage)]
    [InlineData("fx rates", HeaderTabId.FxRates)]
    public void TryParse_AcceptsEnumNamesAndDisplayLabels(string raw, HeaderTabId expected)
    {
        Assert.True(HeaderTabOrder.TryParse(raw, out var actual));
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Move_ShiftsAndClampsAtBounds()
    {
        var upTop = HeaderTabOrder.Move(HeaderTabOrder.DefaultOrder, HeaderTabId.Stats, -1);
        Assert.Equal(HeaderTabOrder.DefaultOrder, upTop);

        var downBottom = HeaderTabOrder.Move(HeaderTabOrder.DefaultOrder, HeaderTabId.QuickControls, +1);
        Assert.Equal(HeaderTabOrder.DefaultOrder, downBottom);

        var moved = HeaderTabOrder.Move(HeaderTabOrder.DefaultOrder, HeaderTabId.Weather, -1);
        Assert.Equal(HeaderTabId.Weather, moved[0]);
        Assert.Equal(HeaderTabId.Stats, moved[1]);
    }

    [Fact]
    public void MoveTo_MovesForwardBackwardAndClamps()
    {
        var toFront = HeaderTabOrder.MoveTo(HeaderTabOrder.DefaultOrder, HeaderTabId.FxRates, -5);
        Assert.Equal(HeaderTabId.FxRates, toFront[0]);
        Assert.Equal(HeaderTabId.Stats, toFront[1]);

        var toEnd = HeaderTabOrder.MoveTo(HeaderTabOrder.DefaultOrder, HeaderTabId.Stats, 99);
        Assert.Equal(HeaderTabId.Stats, toEnd[^1]);
        Assert.Equal(HeaderTabId.Weather, toEnd[0]);
    }

    [Fact]
    public void IsDefaultOrder_DetectsDefaultVsCustom()
    {
        Assert.True(HeaderTabOrder.IsDefaultOrder(HeaderTabOrder.DefaultOrder));
        var custom = HeaderTabOrder.Move(HeaderTabOrder.DefaultOrder, HeaderTabId.FxRates, -1);
        Assert.False(HeaderTabOrder.IsDefaultOrder(custom));
        Assert.True(HeaderTabOrder.IsDefaultOrder(HeaderTabOrder.Move(custom, HeaderTabId.FxRates, +1)));
    }

    [Fact]
    public void SettingsTransfer_PreservesHeaderTabOrderOnExportAndImport()
    {
        var customOrder = new JsonArray("FxRates", "Today", "Stats");
        var settings = new JsonObject
        {
            ["HeaderTabOrder"] = customOrder,
            ["GowaSecret"] = "should-be-stripped",
        };
        var exported = SettingsTransfer.BuildExport(settings, new JsonArray());
        var (parsed, _) = SettingsTransfer.Parse(exported.ToJsonString());

        Assert.True(parsed.TryGetPropertyValue("HeaderTabOrder", out var roundTripped));
        var names = roundTripped!.AsArray().Select(n => n!.GetValue<string>()).ToArray();
        Assert.Equal(new[] { "FxRates", "Today", "Stats" }, names);
    }

    [Fact]
    public void AllDescriptors_MatchMainWindowFeatureTabsInDefaultOrder()
    {
        var doc = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Fixtures", "MainWindow.xaml"));
        var header = doc.Descendants(C + "OverflowTabPanel").Single(e => (string?)e.Attribute(X + "Name") == "HeaderTabsPanel");
        var featureLabels = header.Elements(W + "Button")
            .Where(b => b.Attribute(C + "OverflowTabPanel.IsMoreButton") == null)
            .Select(b => (string?)b.Attribute(XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml/presentation")) ?? string.Empty)
            .ToArray();
        _ = featureLabels;

        var automationNames = header.Elements(W + "Button")
            .Where(b => b.Attribute(C + "OverflowTabPanel.IsMoreButton") == null)
            .Select(b => (string?)b.Attribute("AutomationProperties.Name"))
            .Where(name => name is not null and not "Media" and not "WhatsApp" and not "Email" and not "Discord" and not "Apps")
            .ToArray();

        Assert.Equal(HeaderTabOrder.All.Select(d => d.Label).ToArray(), automationNames);
    }
}

public class HeaderTabSettingsTests
{
    [Fact]
    public void EveryTabSwitchIsABoolSetting()
    {
        var settings = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "MochiDock", "Models", "AppSettings.cs"));
        foreach (var tab in MochiDock.Core.HeaderTabOrder.All)
            Assert.Matches($@"public bool {tab.SettingPropertyName} \{{ get; set; \}}", settings);
    }
}
