using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using FactoryMind.Application.Identity;
using FactoryMind.Infrastructure.Identity;
using FactoryMind.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;
using Xunit;

namespace FactoryMind.IntegrationTests;

public sealed class IdentityFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer postgres = new PostgreSqlBuilder("pgvector/pgvector:pg16@sha256:e6d8e5e37ceb25639628e11ca011b90ff6f2b7beb9c2698b2575f3b0038a4c30")
        .WithPassword(Guid.NewGuid().ToString("N")).Build();
    public WebApplicationFactory<Program> Host { get; private set; } = null!;
    public Guid A { get; } = Guid.NewGuid();
    public Guid B { get; } = Guid.NewGuid();
    public string Password { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) + "!aA2";

    public async Task InitializeAsync()
    {
        await postgres.StartAsync();
        var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        Host = new ApiTestFactory().WithWebHostBuilder(builder => builder
            .UseEnvironment("Production")
            .UseSetting("ConnectionStrings:FactoryMind", postgres.GetConnectionString())
            .UseSetting("Jwt:SigningKey", key));
        await using var scope = Host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FactoryMindDbContext>();
        Assert.Equal(postgres.GetConnectionString(), db.Database.GetConnectionString());
        await db.Database.MigrateAsync();
        db.AddRange(new Factory { Id = A, Name = "Alpha" }, new Factory { Id = B, Name = "Beta" });
        await db.SaveChangesAsync();
        var accounts = scope.ServiceProvider.GetRequiredService<IAccounts>();
        foreach (var role in Permissions.Roles)
            Assert.True(await accounts.ProvisionAsync(role, Password, role, role == "Admin" ? null : A));
        Assert.True(await accounts.ProvisionAsync("Locked", Password, "Operator", B));
        Assert.True(await accounts.ProvisionAsync("Other", Password, "Manager", B));
        Assert.True(await accounts.ProvisionAsync("Dual", Password, "Manager", A));
        var dual = await db.Users.SingleAsync(u => u.UserName == "Dual");
        var operatorRole = await db.Roles.SingleAsync(r => r.Name == "Operator");
        db.UserRoles.Add(new Microsoft.AspNetCore.Identity.IdentityUserRole<Guid>
            { UserId = dual.Id, RoleId = operatorRole.Id });
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""INSERT INTO "FactoryGrant" ("UserId", "FactoryId", "RoleId") VALUES ({dual.Id}, {B}, {operatorRole.Id})""");
        Assert.True(await db.Users.AllAsync(u => u.PasswordHash != null && u.PasswordHash != Password));
    }

    public async Task DisposeAsync()
    {
        if (Host != null) await Host.DisposeAsync();
        await postgres.DisposeAsync();
    }
}

public class IdentityTests(IdentityFixture fixture) : IClassFixture<IdentityFixture>
{
    private const string Auth = "/api/v1/auth/";
    private const string Scope = "/api/v1/access/factories";
    private HttpClient Client()
    {
        var client = fixture.Host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"), HandleCookies = false
        });
        client.DefaultRequestHeaders.Add("X-FactoryMind-Request", "1");
        return client;
    }

    private sealed class Tokens
    {
        public required string AccessToken { get; init; }
        public Guid SessionId { get; init; }
    }

    private static async Task<(Tokens Tokens, string Cookie)> ReadAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cookie = response.Headers.GetValues("Set-Cookie").Single();
        Assert.Contains("httponly", cookie.ToLowerInvariant());
        Assert.Contains("secure", cookie.ToLowerInvariant());
        Assert.Contains("samesite=strict", cookie.ToLowerInvariant());
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(!body.Contains(cookie.Split(';')[0].Split('=')[1]), "Refresh credential exposed in JSON.");
        return ((await response.Content.ReadFromJsonAsync<Tokens>())!, cookie.Split(';')[0]);
    }

    private async Task<(Tokens Tokens, string Cookie)> LoginAsync(HttpClient client, string username)
    {
        using var response = await client.PostAsJsonAsync(Auth + "login", new { username, fixture.Password });
        var pair = await ReadAsync(response);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", pair.Tokens.AccessToken);
        return pair;
    }

    private async Task<HttpResponseMessage> SendCookieAsync(string cookie, string action = "refresh")
    {
        using var client = Client();
        client.DefaultRequestHeaders.Add("Cookie", cookie);
        return await client.PostAsync(Auth + action, null);
    }

    [Fact]
    public async Task WrongPasswordsLockAccountAndNoPublicSignupExists()
    {
        using var client = Client();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Scope)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync(Auth + "register", null)).StatusCode);
        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(Auth + "login",
                new { username = "Locked", password = Guid.NewGuid().ToString() })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(Auth + "login",
            new { username = "Locked", fixture.Password })).StatusCode);
        await using var scope = fixture.Host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FactoryMindDbContext>();
        Assert.True(await db.Users.AnyAsync(u => u.UserName == "Locked" && u.LockoutEnd > DateTimeOffset.UtcNow));
    }

    [Fact]
    public async Task MissingCsrfHeaderAndInvalidBearerAreRejected()
    {
        using var client = Client();
        client.DefaultRequestHeaders.Remove("X-FactoryMind-Request");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync(Auth + "refresh", null)).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "invalid");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Scope)).StatusCode);
    }

    [Fact]
    public async Task RotationThenLogoutInvalidatesBothCredentials()
    {
        using var client = Client();
        var original = await LoginAsync(client, "Operator");
        using var rotated = await SendCookieAsync(original.Cookie);
        var next = await ReadAsync(rotated);
        Assert.True(next.Cookie != original.Cookie);
        Assert.Equal(HttpStatusCode.NoContent, (await SendCookieAsync(next.Cookie, "logout")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Scope)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendCookieAsync(next.Cookie)).StatusCode);
    }

    [Fact]
    public async Task ConcurrentRotationHasOneWinnerAndReplayRevokesFamily()
    {
        using var client = Client();
        var original = await LoginAsync(client, "Technician");
        var replies = await Task.WhenAll(SendCookieAsync(original.Cookie), SendCookieAsync(original.Cookie));
        Assert.Single(replies, r => r.StatusCode == HttpStatusCode.Unauthorized);
        var winner = await ReadAsync(Assert.Single(replies, r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendCookieAsync(winner.Cookie)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Scope)).StatusCode);
    }

    [Fact]
    public async Task RevocationOnlyAffectsOwnedSession()
    {
        using var owner = Client();
        using var other = Client();
        var session = await LoginAsync(owner, "Manager");
        await LoginAsync(other, "Other");
        var path = Auth + "sessions/" + session.Tokens.SessionId;
        Assert.Equal(HttpStatusCode.NoContent, (await other.DeleteAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync(Auth + "session")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await owner.GetAsync(Scope)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendCookieAsync(session.Cookie)).StatusCode);
    }

    [Fact]
    public async Task ExpiredSessionBlocksAccessAndRefresh()
    {
        using var client = Client();
        var session = await LoginAsync(client, "Operator");
        await using var scope = fixture.Host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FactoryMindDbContext>();
        await db.Set<LoginSession>().Where(s => s.Id == session.Tokens.SessionId)
            .ExecuteUpdateAsync(update => update.SetProperty(s => s.ExpiresAt, DateTimeOffset.UtcNow.AddHours(-1)));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Scope)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendCookieAsync(session.Cookie)).StatusCode);
    }

    [Theory]
    [InlineData("Manager", "reports.read")]
    [InlineData("Supervisor", "workorders.accept")]
    [InlineData("Technician", "workorders.execute-assigned")]
    [InlineData("Operator", "incidents.report")]
    public async Task FactoryGrantRestrictsQueriesAndPermissions(string role, string permission)
    {
        using var client = Client();
        await LoginAsync(client, role);
        var factories = await client.GetFromJsonAsync<FactoryInfo[]>(Scope);
        Assert.Equal(fixture.A, Assert.Single(factories!).Id);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"{Scope}/{fixture.A}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{Scope}/{fixture.B}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.GetAsync($"{Scope}/{fixture.A}/permissions/{permission}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{Scope}/{fixture.B}/permissions/{permission}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/access/administration")).StatusCode);
        var forbidden = role == "Manager" ? "incidents.report" : "reports.read";
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"{Scope}/{fixture.A}/permissions/{forbidden}")).StatusCode);
    }

    [Fact]
    public async Task MultipleRolesCannotBeCombinedAcrossFactories()
    {
        using var client = Client();
        await LoginAsync(client, "Dual");
        var factories = await client.GetFromJsonAsync<FactoryInfo[]>(Scope);
        Assert.Equal(2, factories!.Length);
        Assert.Equal(HttpStatusCode.NoContent, (await client.GetAsync($"{Scope}/{fixture.A}/permissions/reports.read")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.GetAsync($"{Scope}/{fixture.B}/permissions/incidents.report")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{Scope}/{fixture.B}/permissions/reports.read")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{Scope}/{fixture.A}/permissions/incidents.report")).StatusCode);
    }

    [Fact]
    public async Task StoredRefreshIsDigestAndTamperedAccessIsRejected()
    {
        using var client = Client();
        var pair = await LoginAsync(client, "Manager");
        var secret = pair.Cookie.Split('=')[1];
        await using var scope = fixture.Host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FactoryMindDbContext>();
        var digest = await db.Database.SqlQuery<string>(
            $"""SELECT "Digest" AS "Value" FROM "RefreshGrant" WHERE "SessionId" = {pair.Tokens.SessionId}""")
            .SingleAsync();
        Assert.True(digest == Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(secret))));
        var jwt = pair.Tokens.AccessToken;
        var pos = jwt.LastIndexOf('.') + 1;
        var tampered = jwt[..pos] + (jwt[pos] == 'A' ? 'B' : 'A') + jwt[(pos + 1)..];
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tampered);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Scope)).StatusCode);
    }

    [Fact]
    public async Task AdminHasNoImplicitOperationalRights()
    {
        using var client = Client();
        await LoginAsync(client, "Admin");
        Assert.Equal(HttpStatusCode.NoContent, (await client.GetAsync("/api/v1/access/administration")).StatusCode);
        Assert.Empty((await client.GetFromJsonAsync<FactoryInfo[]>(Scope))!);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"{Scope}/{fixture.A}/permissions/workorders.accept")).StatusCode);
    }
}
