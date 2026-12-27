using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FactoryMind.Application.Administration;
using FactoryMind.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FactoryMind.IntegrationTests;

public partial class AdministrationTests(IdentityFixture fixture) : IClassFixture<IdentityFixture>
{
    private const string Users = "/api/v1/users";
    private const string Me = "/api/v1/me";
    private const string Sites = "/api/v1/factories";
    private const string Login = "/api/v1/auth/login";
    private sealed record Created(Guid Id);
    private sealed record Session(string AccessToken);

    // Each scenario models a separate site behind one address. Share its limit across all actors.
    private readonly IPAddress siteAddress = new(Guid.NewGuid().ToByteArray());

    private async Task<HttpClient> Client(string username = "Admin")
    {
        var cookies = new CookieContainerHandler
        {
            InnerHandler = fixture.Host.Server.CreateHandler(http => http.Connection.RemoteIpAddress = siteAddress)
        };
        var client = new HttpClient(cookies) { BaseAddress = new Uri("https://localhost") };
        client.DefaultRequestHeaders.Add("X-FactoryMind-Request", "1");
        var login = await client.PostAsJsonAsync(Login, new { username, fixture.Password });
        login.EnsureSuccessStatusCode();
        var token = await login.Content.ReadFromJsonAsync<Session>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token!.AccessToken);
        return client;
    }

    private static async Task<Guid> Create(HttpClient client, string path, object input)
    {
        var response = await client.PostAsJsonAsync(path, input);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<Created>())!.Id;
    }

    [Fact]
    public async Task UserCannotElevateOrAccessAdministration()
    {
        using var client = await Client("Technician");
        var me = await client.GetFromJsonAsync<Account>(Me);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(Users)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync($"{Users}/{me!.Id}/access",
            new[] { new Assignment("Admin", null) })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(Me,
            new { displayName = "Test", email = "test@example.invalid", role = "Admin" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsJsonAsync(Me,
            new Profile("New Name", "tech@example.invalid"))).StatusCode);
        Assert.Equal("New Name", (await client.GetFromJsonAsync<Account>(Me))!.DisplayName);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(Users)).StatusCode);
    }

    [Fact]
    public async Task AdminCannotEditOwnAccessOrDisableSelf()
    {
        using var client = await Client();
        var me = await client.GetFromJsonAsync<Account>(Me);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync($"{Users}/{me!.Id}/access",
            new[] { new Assignment("Manager", fixture.A) })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync($"{Users}/{me.Id}/disable", null)).StatusCode);
    }

    [Fact]
    public async Task UniqueEmailAndGrantChangesAreAtomicAndAudited()
    {
        using var admin = await Client();
        var input = new { username = "NewUser", fixture.Password, profile = new Profile("User", "new@example.invalid"),
            access = new[] { new Assignment("Operator", fixture.A) } };
        var id = await Create(admin, Users, input);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(Users, input with
            { username = "Duplicate", profile = new Profile("Duplicate", "NEW@example.invalid") })).StatusCode);
        Assert.Empty((await admin.GetFromJsonAsync<Page<Account>>(Users + "?q=Duplicate"))!.Items);
        using var original = await Client(input.username);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"{Users}/{id}/access",
            new[] { new Assignment("Manager", Guid.NewGuid()) })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsJsonAsync($"{Users}/{id}/access",
            new[] { new Assignment("Manager", fixture.B) })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await original.GetAsync(Me)).StatusCode);
        using var current = await Client(input.username);
        Assert.Equal(fixture.B, Assert.Single((await current.GetFromJsonAsync<Page<UnitInfo>>(Sites))!.Items).Id);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsync($"{Users}/{id}/disable", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await current.GetAsync(Me)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await current.PostAsync("/api/v1/auth/refresh", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await current.PostAsJsonAsync(Login, new { input.username, fixture.Password })).StatusCode);
        await using var scope = fixture.Host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FactoryMindDbContext>();
        var actions = await db.Database.SqlQuery<string>(
            $"""SELECT "Action" AS "Value" FROM "PrivilegeChange" WHERE "TargetId" = {id} ORDER BY "At" """).ToArrayAsync();
        Assert.Equal(new[] { "created", "assigned", "disabled" }, actions);
    }

    [Fact]
    public async Task ScopeParentAndCodeRulesAreEnforced()
    {
        using var admin = await Client();
        using var staff = await Client("Operator");
        var a = $"{Sites}/{fixture.A}/areas";
        var b = $"{Sites}/{fixture.B}/areas";
        var input = new UnitInput("WELD", "Welding", true);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PostAsJsonAsync(a, input)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await staff.GetAsync(b)).StatusCode);
        var area = await Create(admin, a, input);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(a, input with { Code = "weld" })).StatusCode);
        await Create(admin, b, input);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync($"{b}/{area}/production-lines", input)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsJsonAsync($"{b}/{area}", input)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"{b}/{area}")).StatusCode);
        var path = $"{a}/{area}/production-lines";
        var line = await Create(admin, path, input);
        Assert.Equal(HttpStatusCode.OK, (await staff.GetAsync($"{path}/{line}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"{path}/{line}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsJsonAsync($"{a}/{area}", input with { Active = false })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await staff.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"{a}/{area}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsJsonAsync($"{path}/{line}", input with { Active = false })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"{path}/{line}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"{a}/{area}")).StatusCode);
    }

    [Fact]
    public async Task CompanyIsSingletonAndReferencedFactoriesAreProtected()
    {
        using var admin = await Client();
        const string company = "/api/v1/company";
        var root = Assert.Single((await admin.GetFromJsonAsync<Page<UnitInfo>>(company))!.Items);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsJsonAsync($"{company}/{root.Id}",
            new UnitInput("FM", "FactoryMind", true))).StatusCode);
        var first = await Create(admin, Sites, new UnitInput("F01", "Site 01", true));
        await Create(admin, Sites, new UnitInput("F02", "Site 02", true));
        var page = await admin.GetFromJsonAsync<Page<UnitInfo>>(Sites + "?q=site&size=1&page=2&active=true");
        Assert.Equal(2, page!.Total);
        Assert.Equal("F02", Assert.Single(page.Items).Code);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync(Sites + "?size=0")).StatusCode);
        await Create(admin, Users, new { username = "Bound", fixture.Password, profile = new Profile("Bound", "bound@example.invalid"),
            access = new[] { new Assignment("Manager", first) } });
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsJsonAsync($"{Sites}/{first}", new UnitInput("F01", "Site 01", false))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"{Sites}/{first}")).StatusCode);
    }
}
