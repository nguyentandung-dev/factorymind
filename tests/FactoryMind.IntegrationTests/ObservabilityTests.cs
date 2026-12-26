using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Text.Json;
using FactoryMind.Application.SystemInfo;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FactoryMind.IntegrationTests;

public class ObservabilityTests
{
    private const string Header = "X-Correlation-ID";
    private const string Marker = "synthetic-private-marker";

    [Theory]
    [InlineData(true, 400, "invalid_request")]
    [InlineData(false, 500, "internal_error")]
    public async Task ExceptionsReturnSafeProblems(bool validation, int status, string code)
    {
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
            host.UseEnvironment("Production").ConfigureServices(services =>
                services.AddSingleton<SystemInfoService>(_ =>
                {
                    if (validation) throw new ValidationException(Marker);
                    throw new InvalidOperationException(Marker);
                })));
        using var client = factory.CreateClient();
        var id = Guid.NewGuid().ToString();
        client.DefaultRequestHeaders.Add(Header, id);
        using var response = await client.GetAsync("/api/v1/system/info");
        Assert.Equal(id, response.Headers.GetValues(Header).Single());
        await AssertProblem(response, status, code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Host=127.0.0.1;Port=1;Database=synthetic-private-marker;Timeout=1")]
    public async Task UnavailableDatabaseDoesNotBreakLiveness(string connection)
    {
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
            host.UseSetting("ConnectionStrings:FactoryMind", connection));
        using var client = factory.CreateClient();
        using var ready = await client.GetAsync("/ready");
        await AssertProblem(ready, 503, "not_ready");
        using var live = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.True(Guid.TryParse(live.Headers.GetValues(Header).Single(), out _));
    }

    [Fact]
    public async Task InvalidCorrelationHeaderIsRejectedWithoutReflection()
    {
        await using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(Header, Marker);
        using var response = await client.GetAsync("/api/v1/system/info");
        await AssertProblem(response, 400, "invalid_request");
    }

    [Theory]
    [InlineData("/docs/index.html")]
    [InlineData("/openapi/v1.json")]
    public async Task ProductionHidesDocumentation(string path)
    {
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(
            host => host.UseEnvironment("Production"));
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(path);
        await AssertProblem(response, 404, "not_found");
    }

    [Fact]
    public async Task DevelopmentDocumentsSuccessAndFailure()
    {
        await using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var document = JsonDocument.Parse(await client.GetStringAsync("/openapi/v1.json"));
        var paths = document.RootElement.GetProperty("paths");
        foreach (var path in new[] { "/health", "/ready", "/api/v1/system/info" })
        {
            var responses = paths.GetProperty(path).GetProperty("get").GetProperty("responses");
            foreach (var status in new[] { "200", "400", "500" })
                Assert.True(responses.TryGetProperty(status, out _), path + " " + status);
        }
        Assert.Contains("503", paths.GetProperty("/ready").GetRawText());
        Assert.Contains("Swagger UI", await client.GetStringAsync("/docs/index.html"));
    }

    private static async Task AssertProblem(HttpResponseMessage response, int status, string code)
    {
        Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(Marker, body);
        Assert.DoesNotContain("Exception", body);
        using var json = JsonDocument.Parse(body);
        var root = json.RootElement;
        Assert.Equal(status, root.GetProperty("status").GetInt32());
        Assert.Equal(code, root.GetProperty("code").GetString());
        var id = response.Headers.GetValues(Header).Single();
        Assert.True(Guid.TryParse(id, out _));
        Assert.Equal(id, root.GetProperty("correlationId").GetString());
    }
}
