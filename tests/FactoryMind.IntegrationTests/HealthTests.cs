using System.Net;
using Xunit;

namespace FactoryMind.IntegrationTests;

public class HealthTests
{
    [Fact]
    public async Task HealthEndpointReturnsHealthy()
    {
        await using var factory = new ApiTestFactory();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }
}
