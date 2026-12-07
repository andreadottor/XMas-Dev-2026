using Dottor.BlazorAI.Web.Agents;
using Xunit;

namespace Dottor.BlazorAI.Tests;

public sealed class ToyCatalogTests
{
    private readonly ToyCatalog _catalog = new();

    [Fact]
    public void TelescopeIsOutOfStockAndItsCategoryHasAvailableAlternatives()
    {
        var telescope = Assert.Single(_catalog.Search("  TELESCOPIO  "));
        Assert.False(_catalog.CheckAvailability(telescope.Id)!.InStock);

        var alternatives = _catalog.Search(telescope.Category).Where(toy => toy.Id != telescope.Id);
        Assert.Contains(alternatives, toy => _catalog.CheckAvailability(toy.Id)?.InStock == true);
    }

    [Fact]
    public void UnknownQueriesAndIdsReturnNoMatch()
    {
        Assert.Empty(_catalog.Search(" "));
        Assert.Empty(_catalog.Search("inesistente"));
        Assert.Null(_catalog.CheckAvailability("inesistente"));
    }
}
