using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace FactoryMind.IntegrationTests;

public class SystemInfoTests
{
    [Fact]
    public async Task SystemInfoReturnsOnlyThePublicName()
    {
        await using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/api/v1/system/info");

        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var field = Assert.Single(json.RootElement.EnumerateObject());
        Assert.Equal("name", field.Name);
        Assert.Equal("FactoryMind", field.Value.GetString());
    }
}
