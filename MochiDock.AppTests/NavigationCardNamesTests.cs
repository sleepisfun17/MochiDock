using MochiDock.Core;
using MochiDock.ViewModels;
using Xunit;

namespace MochiDock.AppTests;

public sealed class NavigationCardNamesTests
{
    // NavigationPolicy keeps its own list of card names; a card missing from it sends every click on its tab back to Media.
    [Fact]
    public void EveryCardTabCanBeNavigatedTo()
    {
        var notTabs = new[] { IslandCardType.Summary }; // the Summary card is shown by the app, not chosen from the header
        foreach (var card in Enum.GetValues<IslandCardType>().Except(notTabs))
            Assert.Equal(card.ToString(), NavigationPolicy.Card(card.ToString(), _ => true));
    }
}
