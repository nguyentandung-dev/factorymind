using System.Net.Http.Json;
using FactoryMind.Application.Administration;
using FactoryMind.Application.Assets.Contracts;
using FactoryMind.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;
using static System.Net.HttpStatusCode;

namespace FactoryMind.IntegrationTests;

public partial class AdministrationTests
{
    private async Task<(string Path, AssetInput Input)> SetupAsset(string code, bool secondSite = false)
    {
        using var admin = await Client();
        using var manager = await Client(secondSite ? "Other" : "Manager");
        var site = $"{Sites}/{(secondSite ? fixture.B : fixture.A)}";
        var path = site + "/assets";
        var area = await Create(admin, site + "/areas", new UnitInput(code, "Filling", true));
        var line = await Create(admin, $"{site}/areas/{area}/production-lines", new UnitInput(code, "Line 2", true));
        var type = await Create(manager, path + "/catalog/types", new CatalogInput(code, "Pump", true));
        var maker = await Create(manager, path + "/catalog/manufacturers", new CatalogInput(code, "Tools", true));
        var model = await Create(manager, path + "/catalog/models", new CatalogInput(code, "Flow", true, type, maker));
        return (path, new AssetInput(code, "Feed pump", model, area, line, "SN-" + code, "High", new() { ["kW"] = "12" }));
    }

    [Fact]
    public async Task CodesAreLocalButReferencesCannotCrossFactories()
    {
        var (path, input) = await SetupAsset("shared");
        var (other, foreign) = await SetupAsset("shared", true);
        using var manager = await Client("Manager");
        using var second = await Client("Other");
        var id = await Create(manager, path, input);
        await Create(second, other, foreign);
        var url = $"{path}/{id}";
        var current = (await manager.GetFromJsonAsync<AssetInfo>(url))!;
        var edit = input with { Version = current.Version, Reason = "Relocate" };
        Assert.Equal(NotFound, (await manager.PutAsJsonAsync(url, edit with { ModelId = foreign.ModelId })).StatusCode);
        Assert.Equal(NotFound, (await manager.PutAsJsonAsync(url, edit with
            { AreaId = foreign.AreaId, LineId = foreign.LineId })).StatusCode);
        Assert.Single((await manager.GetFromJsonAsync<AssetEvent[]>(url + "/history"))!);
        Assert.Equal(Conflict, (await manager.PostAsJsonAsync(path + "/catalog/types",
            new CatalogInput(" SHARED ", "Duplicate", true))).StatusCode);
        var catalog = (await second.GetFromJsonAsync<CatalogItem[]>(other + "/catalog"))!;
        var model = catalog.Single(c => c.Id == foreign.ModelId);
        Assert.Equal(NotFound, (await manager.PostAsJsonAsync(path + "/catalog/models",
            new CatalogInput("OTHER", "Foreign", true, model.TypeId, model.ManufacturerId))).StatusCode);
        using var anonymous = fixture.Host.CreateClient();
        Assert.Equal(Unauthorized, (await anonymous.GetAsync(path)).StatusCode);
    }

    [Fact]
    public async Task GrantsCannotBeCombinedAcrossFactories()
    {
        var (path, input) = await SetupAsset("scope");
        using var dual = await Client("Dual");
        var id = await Create(dual, path, input);
        var other = $"{Sites}/{fixture.B}/assets";
        Assert.Equal(Forbidden, (await dual.PostAsJsonAsync(other, input)).StatusCode);
        Assert.Equal(Forbidden, (await dual.PostAsJsonAsync(other + "/catalog/types", new CatalogInput("X", "Y", true))).StatusCode);
        Assert.Equal(NotFound, (await dual.GetAsync($"{other}/{id}")).StatusCode);
        using var outsider = await Client("Other");
        foreach (var suffix in new[] { "", "/catalog", $"/{id}", $"/{id}/history" })
            Assert.Equal(NotFound, (await outsider.GetAsync(path + suffix)).StatusCode);
        Assert.Equal(NotFound, (await outsider.PostAsJsonAsync(other, input)).StatusCode);
        using var admin = await Client();
        Assert.Equal(NotFound, (await admin.GetAsync(path)).StatusCode);
        using var reader = await Client("Operator");
        Assert.Equal(Forbidden, (await reader.PutAsJsonAsync($"{path}/{id}", input)).StatusCode);
        Assert.Equal(Forbidden, (await reader.PostAsJsonAsync($"{path}/{id}/status",
            new ChangeStatus("Stopped", "Unauthorized", Guid.NewGuid()))).StatusCode);
        Assert.Equal(Forbidden, (await reader.DeleteAsync($"{path}/catalog/models/{input.ModelId}")).StatusCode);
        var result = await reader.GetFromJsonAsync<Page<AssetInfo>>(path + "?q=sn-scope&status=Operational&size=1");
        var row = Assert.Single(result!.Items);
        Assert.Equal(id, row.Id);
        Assert.Equal("12", row.Metadata["kW"]);
        Assert.Equal("SCOPE", row.Code);
        Assert.Equal(BadRequest, (await reader.GetAsync(path + "?size=101")).StatusCode);
    }

    [Fact]
    public async Task CodesParentsAndReferencedRecordsAreProtected()
    {
        var (path, input) = await SetupAsset("parents");
        using var manager = await Client("Manager");
        using var admin = await Client();
        await Create(manager, path, input);
        Assert.Equal(Conflict, (await manager.PostAsJsonAsync(path, input with { Code = " PARENTS " })).StatusCode);
        Assert.Equal(NotFound, (await manager.PostAsJsonAsync(path, input with { AreaId = Guid.NewGuid() })).StatusCode);
        Assert.Equal(BadRequest, (await manager.PostAsJsonAsync(path, input with { Criticality = "Unknown" })).StatusCode);
        var catalog = await manager.GetFromJsonAsync<CatalogItem[]>(path + "/catalog");
        var model = catalog!.Single(m => m.Id == input.ModelId);
        var models = path + "/catalog/models";
        var inactive = new CatalogInput(model.Code, model.Name, false, model.TypeId, model.ManufacturerId);
        Assert.Equal(NotFound, (await manager.PostAsJsonAsync(models, inactive with { TypeId = model.ManufacturerId })).StatusCode);
        Assert.Equal(NoContent, (await manager.PutAsJsonAsync($"{models}/{model.Id}", inactive)).StatusCode);
        Assert.Equal(Conflict, (await manager.DeleteAsync($"{models}/{model.Id}")).StatusCode);
        Assert.Equal(Conflict, (await manager.PostAsJsonAsync(path, input with { Code = "NEW" })).StatusCode);
        var line = $"{Sites}/{fixture.A}/areas/{input.AreaId}/production-lines/{input.LineId}";
        Assert.Equal(NoContent, (await admin.PutAsJsonAsync(line, new UnitInput("X", "Inactive", false))).StatusCode);
        Assert.Equal(Conflict, (await admin.DeleteAsync(line)).StatusCode);
        Assert.Empty((await manager.GetFromJsonAsync<Page<AssetInfo>>(path + "?q=sn-parents"))!.Items);
    }

    [Theory]
    [InlineData("Admin")]
    [InlineData("Manager")]
    [InlineData("Supervisor")]
    [InlineData("Technician")]
    [InlineData("Operator")]
    public async Task FactoryRoleMatrix(string role)
    {
        var (path, input) = await SetupAsset(role);
        using var actor = await Client(role);
        using var manager = await Client("Manager");
        var url = $"{path}/{await Create(manager, path, input)}";
        var denied = role == "Admin" ? NotFound : Forbidden;
        var manage = role == "Manager";
        foreach (var read in new[] { path, path + "/catalog", url, url + "/history" })
            Assert.Equal(role == "Admin" ? NotFound : OK, (await actor.GetAsync(read)).StatusCode);
        var type = new CatalogInput(role + "-extra", "Additional", true);
        Assert.Equal(manage ? System.Net.HttpStatusCode.Created : denied, (await actor.PostAsJsonAsync(path + "/catalog/types", type)).StatusCode);
        Assert.Equal(manage ? System.Net.HttpStatusCode.Created : denied, (await actor.PostAsJsonAsync(path, input with { Code = type.Code })).StatusCode);
        var current = (await manager.GetFromJsonAsync<AssetInfo>(url))!;
        Assert.Equal(manage ? NoContent : denied,
            (await actor.PutAsJsonAsync(url, input with { Version = current.Version, Name = "Updated" })).StatusCode);
        using var admin = await Client();
        var lines = $"{Sites}/{fixture.A}/areas/{input.AreaId}/production-lines";
        var line = await Create(admin, lines, new UnitInput("ALT", "New line", true));
        current = (await manager.GetFromJsonAsync<AssetInfo>(url))!;
        var move = input with { LineId = line, Version = current.Version };
        Assert.Equal(BadRequest, (await manager.PutAsJsonAsync(url, move)).StatusCode);
        Assert.Equal(manage ? NoContent : denied, (await actor.PutAsJsonAsync(url, move with { Reason = "Refit" })).StatusCode);
        var history = await manager.GetFromJsonAsync<AssetEvent[]>(url + "/history");
        Assert.Equal(manage ? 2 : 1, history!.Length);
        if (manage)
        {
            Assert.Equal(input.LineId, history[0].FromLineId);
            Assert.Equal(line, history[0].ToLineId);
            Assert.Equal("Refit", history[0].Reason);
            Assert.Equal(role, history[0].Actor);
            Assert.Equal(TimeSpan.Zero, history[0].At.Offset);
        }
        foreach (var target in new[] { "Stopped", "Maintenance", "Operational", "Stopped", "Operational", "Stopped", "Maintenance", "Stopped", "Retired" })
        {
            current = (await manager.GetFromJsonAsync<AssetInfo>(url))!;
            var change = new ChangeStatus(target, "Inspection", current.Version);
            var allowed = manage || role == "Supervisor" && target != "Retired";
            Assert.Equal(allowed ? NoContent : denied, (await actor.PostAsJsonAsync(url + "/status", change)).StatusCode);
            if (!allowed) Assert.Equal(NoContent, (await manager.PostAsJsonAsync(url + "/status", change)).StatusCode);
        }
    }

    [Fact]
    public async Task StatusChangesAreAtomicVersionedAndAppendOnly()
    {
        var (path, input) = await SetupAsset("history");
        using var manager = await Client("Manager");
        using var supervisor = await Client("Supervisor");
        var url = $"{path}/{await Create(manager, path, input)}";
        var current = (await manager.GetFromJsonAsync<AssetInfo>(url))!;
        var stop = new ChangeStatus("Stopped", "Safety inspection", current.Version);
        Assert.Equal(BadRequest, (await supervisor.PostAsJsonAsync(url + "/status", stop with { Reason = " " })).StatusCode);
        Assert.Equal(BadRequest, (await manager.PostAsJsonAsync(url + "/status", new
            { stop.Status, stop.Version, stop.Reason, actor = "AI" })).StatusCode);
        Assert.Equal(Conflict, (await manager.PostAsJsonAsync(url + "/status", stop with { Status = "Retired" })).StatusCode);
        var requests = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => supervisor.PostAsJsonAsync(url + "/status", stop)));
        Assert.Single(requests, r => r.StatusCode == NoContent);
        Assert.Single(requests, r => r.StatusCode == Conflict);
        var stopped = (await manager.GetFromJsonAsync<AssetInfo>(url))!;
        var retire = new ChangeStatus("Retired", "End of life", stopped.Version);
        Assert.Equal(Forbidden, (await supervisor.PostAsJsonAsync(url + "/status", retire)).StatusCode);
        Assert.Equal(NoContent, (await manager.PostAsJsonAsync(url + "/status", retire)).StatusCode);
        var retired = (await manager.GetFromJsonAsync<AssetInfo>(url))!;
        Assert.Equal(Conflict, (await manager.PostAsJsonAsync(url + "/status", stop with { Version = retired.Version })).StatusCode);
        Assert.Equal(Conflict, (await manager.PutAsJsonAsync(url, input)).StatusCode);
        var history = await manager.GetFromJsonAsync<AssetEvent[]>(url + "/history");
        Assert.Equal(3, history!.Length);
        Assert.Equal("Supervisor", history[1].Actor);
        Assert.Equal(stop.Reason, history[1].Reason);
        Assert.Equal("Operational", history[1].From);
        Assert.Equal("Stopped", history[1].To);
        Assert.True(history[1].At <= DateTimeOffset.UtcNow);
        await using var scope = fixture.Host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FactoryMindDbContext>();
        var error = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlInterpolatedAsync($"""DELETE FROM "AssetEventRecord" WHERE "AssetId" = {current.Id}"""));
        Assert.Equal("P0001", error.SqlState);
    }
}
