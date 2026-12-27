using FactoryMind.Domain.SpareParts;
using Xunit;

namespace FactoryMind.UnitTests;

public class InventoryTests
{
    [Fact]
    public void StockCannotGoNegativeOrRoundAwayInvalidPrecision()
    {
        Assert.Null(Inventory.Balance(1m, -1.001m));
        Assert.Null(Inventory.Balance(Inventory.Maximum, 0.001m));
        Assert.False(Inventory.Quantity(0.0001m));
        Assert.False(Inventory.Price(0.00001m));
        Assert.Equal(0m, Inventory.Balance(0.123m, -0.123m));
    }

    [Fact]
    public void FractionalTimeRoundsOncePerEntry()
    {
        Assert.Equal(0.0033333m, Inventory.Labor(TimeSpan.FromSeconds(1), 12m));
        Assert.Equal(15.06255m, Inventory.Labor(TimeSpan.FromMinutes(90), 10.0417m));
        Assert.Equal(23_999_999_976m, Inventory.Labor(TimeSpan.FromHours(24), Inventory.Maximum));
    }
}
