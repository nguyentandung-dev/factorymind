using FactoryMind.Domain.Assets;
using Xunit;
using static FactoryMind.Domain.Assets.EquipmentStatus;

namespace FactoryMind.UnitTests;

public class EquipmentTests
{
    [Theory]
    [InlineData(Operational, Stopped)]
    [InlineData(Stopped, Operational, Maintenance, Retired)]
    [InlineData(Maintenance, Operational, Stopped, Retired)]
    [InlineData(Retired)]
    public void OnlyExplicitTransitionsAreAllowed(EquipmentStatus from, params EquipmentStatus[] allowed)
    {
        foreach (var target in Enum.GetValues<EquipmentStatus>())
            Assert.Equal(allowed.Contains(target), EquipmentLifecycle.Allows(from, target));
        Assert.False(EquipmentLifecycle.Allows(from, (EquipmentStatus)999));
    }
}
