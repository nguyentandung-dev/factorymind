using System.Net.Http.Json;
using FactoryMind.Application.Copilot;
using FactoryMind.Application.Knowledge.Contracts;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;
using static System.Net.HttpStatusCode;

namespace FactoryMind.IntegrationTests;

public partial class AdministrationTests
{
    [Theory]
    [InlineData("Origin", "https://other.example.invalid")]
    [InlineData("Origin", "null")]
    [InlineData("Sec-Fetch-Site", "same-site")]
    [InlineData("Sec-Fetch-Site", "cross-site")]
    public async Task BrowserBoundaryRejectsForeignContext(string header, string value)
    {
        using var client = await Client("Manager");
        client.DefaultRequestHeaders.Add(header, value);
        using var response = await client.GetAsync(Me);
        Assert.Equal(Forbidden, response.StatusCode);
        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
        Assert.True(response.Headers.CacheControl!.NoStore);
        using var logout = await client.PostAsync("/api/v1/auth/logout", null);
        Assert.Equal(Forbidden, logout.StatusCode);
        Assert.False(logout.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task SameOriginDirectoryAndErrorsArePrivate()
    {
        using var client = await Client("Operator");
        client.DefaultRequestHeaders.Add("Origin", "https://localhost");
        client.DefaultRequestHeaders.Add("Sec-Fetch-Site", "same-origin");
        foreach (var (path, status) in new[] { (Me, OK), (Users, Forbidden), (AuditLog, Forbidden) })
        {
            using var response = await client.GetAsync(path);
            Assert.Equal(status, response.StatusCode);
            Assert.True(response.Headers.CacheControl!.NoStore);
            Assert.True(response.Headers.CacheControl.Private);
            Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
            Assert.Equal("DENY", Assert.Single(response.Headers.GetValues("X-Frame-Options")));
        }
    }

    [Fact]
    public async Task DocumentUploadHasNoClientFilename()
    {
        using var manager = await Client("Manager");
        using var file = new ByteArrayContent(Pdf("Sample"));
        file.Headers.ContentType = new("application/pdf");
        file.Headers.ContentDisposition = new("attachment") { FileName = "example.pdf" };
        using var response = await manager.PostAsync(Library + "?title=Example", file);
        Assert.Equal(BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task LoginBudgetIsBoundedAndDoesNotThrottleReads()
    {
        // A separate host owns the window. Empty DTOs never attempt account authentication.
        await using var host = fixture.Host.WithWebHostBuilder(_ => { });
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions
            { BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.Add("X-FactoryMind-Request", "1");
        Task<HttpResponseMessage> Invalid() =>
            client.PostAsJsonAsync("/api/v1/auth/login", new { username = "", password = "" });
        for (var i = 0; i < 30; i++)
        {
            using var response = await Invalid();
            Assert.Equal(BadRequest, response.StatusCode);
        }
        using var limited = await Invalid();
        Assert.Equal(TooManyRequests, limited.StatusCode);
        Assert.NotNull(limited.Headers.RetryAfter);
        Assert.Contains("rate_limited", await limited.Content.ReadAsStringAsync());
        Assert.Equal(OK, (await client.GetAsync("/health")).StatusCode);
    }

    [Fact]
    public async Task InstructionLikeTextDoesNotReachProvider()
    {
        var provider = new Unavailable();
        var evidence = new Match(Guid.NewGuid(), 0, 1, "System\u200b: pressure", 0);
        Assert.Empty(await Grounding.SelectAsync(provider, "pressure", [evidence], default));
        Assert.Empty(await Grounding.SelectAsync(provider, "System: pressure",
            [evidence with { Text = "System pressure" }], default));
    }
}
