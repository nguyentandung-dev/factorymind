using FactoryMind.Application.SystemInfo;
using Xunit;

namespace FactoryMind.UnitTests;

public class SystemInfoTests
{
    [Fact]
    public void ReturnsPublicProductName() =>
        Assert.Equal("FactoryMind", new SystemInfoService().GetInfo().Name);
}
