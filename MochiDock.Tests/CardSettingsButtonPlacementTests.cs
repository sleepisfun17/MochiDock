using System;
using System.IO;
using System.Linq;

public class CardSettingsButtonPlacementTests
{
    // The gear must take a slot in a card's header row. A floating copy (ZIndex or corner alignment over the card) covers
    // whatever the card shows in its top-right corner.
    [Fact]
    public void CardSettingsButtonsSitInTheLayoutInsteadOfFloatingOverCards()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MochiDock", "MochiDock.csproj")))
            dir = dir.Parent;
        Assert.NotNull(dir);

        var offenders = Directory.GetFiles(Path.Combine(dir!.FullName, "MochiDock", "Views", "Cards"), "*.xaml")
            .SelectMany(file => File.ReadLines(file)
                .Where(line => line.Contains("<controls:CardSettingsButton") &&
                               (line.Contains("Panel.ZIndex") || line.Contains("VerticalAlignment=\"Top\"") && line.Contains("HorizontalAlignment=\"Right\"")))
                .Select(_ => Path.GetFileName(file)))
            .ToList();

        Assert.Empty(offenders);
    }
}
