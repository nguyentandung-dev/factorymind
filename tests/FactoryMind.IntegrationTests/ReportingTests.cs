using System.Net.Http.Json;
using System.Text.Json;
using FactoryMind.Application.Administration;
using FactoryMind.Application.SpareParts.Contracts;
using FactoryMind.Application.WorkOrders.Contracts;
using FactoryMind.Infrastructure;
using FactoryMind.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;
using static System.Net.HttpStatusCode;

namespace FactoryMind.IntegrationTests;

public partial class AdministrationTests
{
    private const string Inbox = "/api/v1/notifications";
    private const string AuditLog = "/api/v1/audit";
    private sealed record Alert(long Id, Guid EntityId, string Kind, bool Read);

    [Fact]
    public async Task DeliveryRecoversFromFailureWithoutLosingAssignmentOrReadState()
    {
        using var supervisor = await Client("Supervisor");
        using var tech = await Client("Technician");
        using var manager = await Client("Manager");
        await using var scope = fixture.Host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FactoryMindDbContext>();
        var delivery = scope.ServiceProvider.GetRequiredService<NotificationDelivery>();
        var (_, model) = await SetupAsset("notice-pdf");
        var version = await PublishPdf(manager, model.ModelId, ["private document text"]);
        while (await Ingest(fixture.Host.Services)) { }
        await db.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION reject_delivery() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'offline'; END $$;
            CREATE TRIGGER reject_delivery BEFORE INSERT ON "Notice" FOR EACH ROW EXECUTE FUNCTION reject_delivery();
            """);
        Guid id;
        try
        {
            var path = await AssignedOrder(supervisor, tech, Corrective(await Machine("notice")));
            id = (await tech.GetFromJsonAsync<OrderDetails>(path))!.Order.Id;
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE "WorkOrder" SET "DueAt" = now() - interval '1 hour' WHERE "Id" = {id}
                """);
            await Assert.ThrowsAsync<PostgresException>(() => delivery.Deliver(default));
            Assert.Equal(OK, (await tech.GetAsync(path)).StatusCode);
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync("""
                DROP TRIGGER reject_delivery ON "Notice";
                DROP FUNCTION reject_delivery();
                """);
        }
        // Independent worker scopes can observe the same committed facts after a failure.
        async Task Sweep()
        {
            await using var worker = fixture.Host.Services.CreateAsyncScope();
            await worker.ServiceProvider.GetRequiredService<NotificationDelivery>().Deliver(default);
        }
        await Task.WhenAll(Sweep(), Sweep(), Sweep());
        async Task<Alert[]> Notices() => (await tech.GetFromJsonAsync<Alert[]>(Inbox))!.Where(a => a.EntityId == id).ToArray();
        var alerts = await Notices();
        var assignment = Assert.Single(alerts, a => a.Kind == "Work assigned");
        Assert.Single(alerts, a => a.Kind == "Work overdue");
        Assert.Single((await manager.GetFromJsonAsync<Alert[]>(Inbox))!, a => a.EntityId == version && a.Kind == "Ingestion ready");
        var url = $"{Inbox}/{assignment.Id}";
        Assert.Equal(NotFound, (await supervisor.PutAsJsonAsync(url, new { read = true })).StatusCode);
        Assert.Equal(NoContent, (await tech.PutAsJsonAsync(url, new { read = true })).StatusCode);
        await delivery.Deliver(default);
        Assert.Equal(2, (await Notices()).Length);
        Assert.True(Assert.Single(await Notices(), a => a.Id == assignment.Id).Read);
        Assert.Equal(NoContent, (await tech.PutAsJsonAsync(url, new { read = false })).StatusCode);
        Assert.False(Assert.Single(await Notices(), a => a.Id == assignment.Id).Read);
    }

    [Fact]
    public async Task AuditIsPrivateImmutableAndContainsOnlyCommandMetadata()
    {
        using var admin = await Client();
        using var supervisor = await Client("Supervisor");
        using var tech = await Client("Technician");
        var path = await AssignedOrder(supervisor, tech, Corrective(await Machine("audit")) with
            { Description = "password token prompt private document text" });
        var id = (await tech.GetFromJsonAsync<OrderDetails>(path))!.Order.Id;
        var actor = (await supervisor.GetFromJsonAsync<Account>(Me))!.Id;
        var query = $"{AuditLog}?entity=WorkOrder&entityId={id}&actor={actor}&factory={fixture.A}&size=1";
        Assert.Equal(Forbidden, (await supervisor.GetAsync(query)).StatusCode);
        admin.DefaultRequestHeaders.Authorization = null;
        Assert.Equal(Unauthorized, (await admin.GetAsync(query)).StatusCode);
        using var reader = await Client();
        var first = Assert.Single(await reader.GetFromJsonAsync<JsonElement[]>(query) ?? []);
        Assert.Equal("ASSIGN", first.GetProperty("action").GetString());
        Assert.Equal(new[] { "action", "actor", "at", "entity", "entityId", "factory", "id" },
            first.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.DoesNotContain("password", first.ToString());
        var cursor = first.GetProperty("id").GetInt64();
        var next = Assert.Single(await reader.GetFromJsonAsync<JsonElement[]>(query + "&before=" + cursor) ?? []);
        Assert.Equal("APPROVE", next.GetProperty("action").GetString());
        Assert.Empty(await reader.GetFromJsonAsync<JsonElement[]>(query + "&to=2001-01-01") ?? []);
        Assert.Empty(await reader.GetFromJsonAsync<JsonElement[]>(query + "&action=DELETE") ?? []);
        Assert.False((await reader.DeleteAsync(AuditLog + "/" + cursor)).IsSuccessStatusCode);
        await using var scope = fixture.Host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FactoryMindDbContext>();
        await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"""DELETE FROM "AuditEntry" WHERE "Id" = {cursor}"""));
    }

    [Fact]
    public async Task DashboardClipsUnionsAndSeparatesConfirmedCosts()
    {
        var isolated = new IdentityFixture();
        try
        {
            await isolated.InitializeAsync();
            await new AdministrationTests(isolated).CheckDashboard();
        }
        finally { await isolated.DisposeAsync(); }
    }

    private async Task CheckDashboard()
    {
        using var manager = await Client("Manager");
        using var supervisor = await Client("Supervisor");
        using var tech = await Client("Technician");
        using var other = await Client("Other");
        var query = $"{Sites}/{fixture.A}/dashboard?from=2018-03-02&to=2018-03-02";
        Assert.Equal(Forbidden, (await other.GetAsync(query)).StatusCode);
        Assert.Equal(Forbidden, (await tech.GetAsync(query)).StatusCode);
        var asset = await Machine("union");
        using var op = await Client("Operator");
        await Submit(op, asset);
        var late = await Draft(supervisor, Corrective(asset));
        await using var scope = fixture.Host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FactoryMindDbContext>();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "WorkOrder" SET "DueAt" = now() - interval '1 hour' WHERE "Id" = {late.Id}
            """);
        var part = await Create(manager, Stock, Bearing("kpi"));
        Assert.Equal(OK, (await MoveStock(manager, part, new("ADJUST", 4, "Delivery"))).StatusCode);
        async Task Repair(Guid machine, string start, string end, string currency)
        {
            var order = await StartRepair(supervisor, tech, machine);
            var path = $"{Orders}/{order.Id}";
            async Task<OrderDetails> Read() => (await tech.GetFromJsonAsync<OrderDetails>(path))!;
            async Task<WorkCommand> Current() => new((await Read()).Order.Version);
            Assert.Equal(NoContent, (await manager.PostAsJsonAsync(Stock + "/rates", new RateInput(12, currency))).StatusCode);
            Assert.Equal(NoContent, await Command(tech, path, "downtime", (await Current()) with { Start = start, End = end }));
            if (currency == "USD")
            {
                Assert.Equal(OK, (await MoveStock(tech, part, new("ISSUE", 3, "Repair", order.Id,
                    Version: (await Current()).Version))).StatusCode);
                var issue = Assert.Single(await Ledger(manager, part), m => m.Kind == "ISSUE");
                Assert.Equal(OK, (await MoveStock(tech, part, new("RETURN", 1, "Extra", order.Id, issue.Id,
                    (await Current()).Version))).StatusCode);
            }
            if (currency != "GBP")
                Assert.Equal(NoContent, await Command(tech, path, "labor", (await Current()) with { Start = start, End = end }));
            foreach (var check in (await Read()).Execution.Checklist)
                Assert.Equal(NoContent, await Command(tech, path, "check", (await Current()) with { ItemId = check.Id, Done = true }));
            Assert.Equal(NoContent, await Command(tech, path, "submit", (await Current()) with { Summary = "Fixed" }));
            Assert.Equal(NoContent, await Command(supervisor, path, "accept", (await Current()) with { Outcome = "Verified", RootCause = "Wear" }));
        }
        await Repair(asset, "2018-03-01T23:00:00Z", "2018-03-02T02:00:00Z", "EUR");
        await Repair(asset, "2018-03-02T01:00:00Z", "2018-03-02T04:00:00Z", "GBP");
        await Repair(await Machine("union-b"), "2018-03-02T03:00:00Z", "2018-03-02T06:00:00Z", "USD");
        var result = await manager.GetFromJsonAsync<JsonElement>(query);
        Assert.Equal(0, result.GetProperty("workOrders").GetInt32());
        Assert.Equal(JsonValueKind.Null, result.GetProperty("mttrHours").ValueKind);
        Assert.Equal(7, result.GetProperty("downtimeHours").GetDouble());
        result = await manager.GetFromJsonAsync<JsonElement>($"{Sites}/{fixture.A}/dashboard?from=2018-03-01&to=2099-12-31");
        Assert.Equal(4, result.GetProperty("workOrders").GetInt32());
        Assert.Equal(1, result.GetProperty("incidents").GetInt32());
        Assert.Equal(1, result.GetProperty("overdue").GetInt32());
        Assert.Equal(8, result.GetProperty("downtimeHours").GetDouble());
        Assert.Equal(3, result.GetProperty("mttrHours").GetDouble());
        Assert.Equal(JsonValueKind.Null, result.GetProperty("mtbfHours").ValueKind);
        var costs = result.GetProperty("costs");
        Assert.Equal(36, costs.GetProperty("EUR").GetDecimal());
        Assert.Equal(60.6912m, costs.GetProperty("USD").GetDecimal());
    }
}
