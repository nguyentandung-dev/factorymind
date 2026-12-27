using System.Net.Http.Json;
using FactoryMind.Application.Assets.Contracts;
using FactoryMind.Application.SpareParts.Contracts;
using FactoryMind.Application.WorkOrders.Contracts;
using FactoryMind.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;
using static System.Net.HttpStatusCode;

namespace FactoryMind.IntegrationTests;

public partial class AdministrationTests
{
    private string Stock => $"{Sites}/{fixture.A}/parts";
    private static PartInput Bearing(string code, params Guid[] models) =>
        new(code, "Sealed bearing", "each", 2, 12.3456m, "USD", models);

    private async Task<HttpResponseMessage> MoveStock(HttpClient user, Guid part, MovementInput input, string? key = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Stock}/{part}/movements")
            { Content = JsonContent.Create(input) };
        request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString());
        return await user.SendAsync(request);
    }

    private async Task<MovementInfo[]> Ledger(HttpClient user, Guid part) =>
        (await user.GetFromJsonAsync<MovementInfo[]>($"{Stock}/{part}/movements"))!;

    private async Task<OrderInfo> StartRepair(HttpClient supervisor, HttpClient tech, Guid asset)
    {
        var path = await AssignedOrder(supervisor, tech, Corrective(asset));
        var order = (await tech.GetFromJsonAsync<OrderDetails>(path))!.Order;
        Assert.Equal(NoContent, await Command(tech, path, "start", new(order.Version)));
        return (await tech.GetFromJsonAsync<OrderDetails>(path))!.Order;
    }

    [Fact]
    public async Task CatalogScopesCodesModelsAndManagerOnlyAdjustments()
    {
        using var manager = await Client("Manager");
        using var supervisor = await Client("Supervisor");
        using var tech = await Client("Technician");
        using var other = await Client("Other");
        var (_, foreign) = await SetupAsset("stock-abroad", true);
        var input = Bearing("scoped");
        Assert.Equal(Forbidden, (await supervisor.PostAsJsonAsync(Stock, input)).StatusCode);
        Assert.Equal(Forbidden, (await tech.GetAsync(Stock)).StatusCode);
        Assert.Equal(NotFound, (await other.GetAsync(Stock)).StatusCode);
        Assert.Equal(BadRequest, (await manager.PostAsJsonAsync(Stock, Bearing("bad", foreign.ModelId))).StatusCode);
        foreach (var invalid in new[] { input with { Minimum = -1 }, input with { UnitCost = -2 },
            input with { Currency = "x" }, input with { Unit = "" }, input with { UnitCost = 0.00001m } })
            Assert.Equal(BadRequest, (await manager.PostAsJsonAsync(Stock, invalid)).StatusCode);
        var id = await Create(manager, Stock, input);
        Assert.Equal(Conflict, (await manager.PostAsJsonAsync(Stock, input with { Code = " SCOPED " })).StatusCode);
        var abroad = await Create(other, $"{Sites}/{fixture.B}/parts", input);
        var receive = new MovementInput("ADJUST", 3.5m, "Count");
        Assert.Equal(NotFound, (await MoveStock(manager, abroad, receive)).StatusCode);
        Assert.Equal(Forbidden, (await MoveStock(supervisor, id, receive)).StatusCode);
        Assert.Equal(Forbidden, (await MoveStock(tech, id, receive)).StatusCode);
        Assert.Equal(Forbidden, (await supervisor.PostAsJsonAsync(Stock + "/rates", new RateInput(1, "USD"))).StatusCode);
        Assert.Equal(BadRequest, (await manager.PostAsJsonAsync($"{Stock}/{id}/movements", receive)).StatusCode);
        Assert.Equal(Conflict, (await MoveStock(manager, id, receive with { Quantity = -1 })).StatusCode);
        Assert.Equal(OK, (await MoveStock(manager, id, receive, "stock-count")).StatusCode);
        Assert.Equal(OK, (await MoveStock(manager, id, receive, "stock-count")).StatusCode);
        Assert.Equal(Conflict, (await MoveStock(manager, id, receive with { Quantity = 1 }, "stock-count")).StatusCode);
        Assert.Equal(OK, (await MoveStock(manager, id, receive with { Quantity = -0.125m })).StatusCode);
        var ledger = await Ledger(supervisor, id);
        Assert.Equal(2, ledger.Length);
        Assert.Equal(3.375m, ledger[0].Balance);
        Assert.Equal(ledger.Sum(l => l.Delta), ledger[0].Balance);
        await using var scope = fixture.Host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FactoryMindDbContext>();
        var error = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"""DELETE FROM "StockMovement" WHERE "PartId" = {id}"""));
        Assert.Equal("P0001", error.SqlState);
    }

    [Fact]
    public async Task ConcurrentIssuesAcrossOrdersSerializeAndReplayOnlyOnce()
    {
        using var manager = await Client("Manager");
        using var supervisor = await Client("Supervisor");
        using var tech = await Client("Technician");
        using var other = await Client("Other");
        var asset = await Machine("stock-race");
        var first = await StartRepair(supervisor, tech, asset);
        var second = await StartRepair(supervisor, tech, asset);
        var part = await Create(manager, Stock, Bearing("race"));
        var issue = new MovementInput("ISSUE", 1, "Replace", first.Id, Version: first.Version);
        using var admin = await Client("Admin");
        await AddTech(admin, "StockObserver", fixture.A);
        using var unassigned = await Client("StockObserver");
        Assert.Equal(NotFound, (await unassigned.GetAsync($"{Stock}/orders/{first.Id}")).StatusCode);
        Assert.Equal(NotFound, (await MoveStock(unassigned, part, issue)).StatusCode);
        Assert.Equal(Conflict, (await MoveStock(tech, part, issue, "empty")).StatusCode);
        Assert.Equal(OK, (await MoveStock(manager, part, new("ADJUST", 1, "Receive"))).StatusCode);
        var foreign = await Create(other, $"{Sites}/{fixture.B}/parts", Bearing("race"));
        Assert.Equal(NotFound, (await MoveStock(tech, foreign, issue)).StatusCode);
        Assert.Equal(Forbidden, (await MoveStock(manager, part, issue)).StatusCode);
        var results = await Task.WhenAll(MoveStock(tech, part, issue, "empty"),
            MoveStock(tech, part, issue with { OrderId = second.Id, Version = second.Version }, "other"));
        Assert.Single(results, r => r.StatusCode == Conflict);
        Assert.Single(results, r => r.StatusCode == OK);
        var moves = await Ledger(manager, part);
        var winner = Assert.Single(moves, m => m.Kind == "ISSUE");
        var order = winner.OrderId == first.Id ? first : second;
        var key = winner.OrderId == first.Id ? "empty" : "other";
        var request = issue with { OrderId = order.Id, Version = order.Version };
        var retries = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => MoveStock(tech, part, request, key)));
        foreach (var response in retries)
        {
            Assert.Equal(OK, response.StatusCode);
            Assert.Equal(winner.Id, (await response.Content.ReadFromJsonAsync<Created>())!.Id);
        }
        Assert.Equal(Conflict, (await MoveStock(tech, part, request with { Quantity = 2 }, key)).StatusCode);
        Assert.Equal(0m, (await Ledger(manager, part)).Sum(m => m.Delta));
        var details = await tech.GetFromJsonAsync<OrderDetails>($"{Orders}/{order.Id}");
        Assert.Single(details!.History, h => h.Action == "ISSUE");
        var materials = (await tech.GetFromJsonAsync<OrderMaterials>($"{Stock}/orders/{order.Id}"))!;
        Assert.Null(materials.Costs);
        Assert.Null(Assert.Single(materials.Movements).UnitCost);
        var giveBack = new MovementInput("RETURN", 1, "Unused", order.Id, winner.Id, materials.Version);
        var returns = await Task.WhenAll(MoveStock(tech, part, giveBack), MoveStock(tech, part, giveBack));
        Assert.Single(returns, r => r.StatusCode == OK);
        Assert.Single(returns, r => r.StatusCode == Conflict);
        Assert.Equal(1m, (await Ledger(manager, part)).Sum(m => m.Delta));
    }

    [Fact]
    public async Task StockRollbackPreservesBalanceAuditVersionAndKey()
    {
        using var manager = await Client("Manager");
        using var supervisor = await Client("Supervisor");
        using var tech = await Client("Technician");
        var part = await Create(manager, Stock, Bearing("rollback"));
        Assert.Equal(OK, (await MoveStock(manager, part, new("ADJUST", 2, "Opening count"))).StatusCode);
        var order = await StartRepair(supervisor, tech, await Machine("stock-rollback"));
        var path = $"{Orders}/{order.Id}";
        var before = (await tech.GetFromJsonAsync<OrderDetails>(path))!;
        var issue = new MovementInput("ISSUE", 2, "Repair", order.Id, Version: order.Version);
        await using var scope = fixture.Host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FactoryMindDbContext>();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION fail_stock_commit() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'Forced stock failure'; END; $$;
            CREATE CONSTRAINT TRIGGER fail_stock_commit AFTER INSERT ON "StockMovement"
            DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION fail_stock_commit();
            """);
        try
        {
            Assert.Equal(InternalServerError, (await MoveStock(tech, part, issue, "retry-stock")).StatusCode);
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync("""
                DROP TRIGGER fail_stock_commit ON "StockMovement";
                DROP FUNCTION fail_stock_commit();
                """);
        }
        var after = (await tech.GetFromJsonAsync<OrderDetails>(path))!;
        Assert.Equal(before.Order, after.Order);
        Assert.Equal(before.History, after.History);
        Assert.Equal(2m, Assert.Single(await Ledger(manager, part)).Balance);
        Assert.Equal(2m, (await manager.GetFromJsonAsync<StockCatalog>(Stock))!.Parts.Single(p => p.Id == part).OnHand);
        Assert.Equal(OK, (await MoveStock(tech, part, issue, "retry-stock")).StatusCode);
        Assert.Equal(0m, (await Ledger(manager, part))[0].Balance);
    }

    [Fact]
    public async Task ConfirmedCostsKeepHistoricalPricesRatesAndCurrencyAfterClosure()
    {
        using var manager = await Client("Manager");
        using var supervisor = await Client("Supervisor");
        using var tech = await Client("Technician");
        var asset = await Machine("stock-cost");
        var machine = (await manager.GetFromJsonAsync<AssetInfo>($"{Sites}/{fixture.A}/assets/{asset}"))!;
        var order = await StartRepair(supervisor, tech, asset);
        var path = $"{Orders}/{order.Id}";
        async Task<OrderMaterials> Read() =>
            (await supervisor.GetFromJsonAsync<OrderMaterials>($"{Stock}/orders/{order.Id}"))!;
        async Task<WorkCommand> Current() => new((await Read()).Version);
        async Task Rate(decimal amount) => Assert.Equal(NoContent,
            (await manager.PostAsJsonAsync(Stock + "/rates", new RateInput(amount, "EUR"))).StatusCode);
        var input = Bearing("cost", machine.ModelId);
        var part = await Create(manager, Stock, input);
        var (_, incompatible) = await SetupAsset("different-model");
        var wrong = await Create(manager, Stock, Bearing("incompatible", incompatible.ModelId));
        foreach (var id in new[] { part, wrong })
            Assert.Equal(OK, (await MoveStock(manager, id, new("ADJUST", 5, "Delivery"))).StatusCode);
        var issue = new MovementInput("ISSUE", 3, "Installed", order.Id, Version: order.Version);
        Assert.Equal(Conflict, (await MoveStock(tech, wrong, issue)).StatusCode);
        Assert.DoesNotContain((await Read()).Available, p => p.Id == wrong);
        Assert.Equal(OK, (await MoveStock(tech, part, issue)).StatusCode);
        var issued = Assert.Single((await Read()).Movements);
        var stock = (await manager.GetFromJsonAsync<StockCatalog>(Stock))!.Parts.Single(p => p.Id == part);
        Assert.Equal(OK, (await manager.PutAsJsonAsync($"{Stock}/{part}",
            input with { Version = stock.Version, UnitCost = 99, Currency = "GBP", ModelIds = [] })).StatusCode);
        await Rate(20.5001m);
        Assert.Equal(NoContent, await Command(tech, path, "labor", (await Current()) with
            { Start = "2023-03-01T10:00:00Z", End = "2023-03-01T11:30:00Z" }));
        await Rate(70m);
        Assert.Empty((await Read()).Costs!.Labor);
        foreach (var check in (await supervisor.GetFromJsonAsync<OrderDetails>(path))!.Execution.Checklist)
            Assert.Equal(NoContent, await Command(tech, path, "check", (await Current()) with { ItemId = check.Id, Done = true }));
        Assert.Equal(NoContent, await Command(tech, path, "submit", (await Current()) with { Summary = "Done" }));
        Assert.Equal(NoContent, await Command(supervisor, path, "accept",
            (await Current()) with { Outcome = "Passed", RootCause = "Wear" }));
        var giveBack = new MovementInput("RETURN", 1.25m, "Unused", order.Id, issued.Id, (await Read()).Version);
        Assert.Equal(Conflict, (await MoveStock(tech, part, giveBack)).StatusCode);
        Assert.Equal(Conflict, (await MoveStock(supervisor, part, giveBack with { Quantity = 4 })).StatusCode);
        Assert.Equal(NotFound, (await MoveStock(supervisor, wrong, giveBack)).StatusCode);
        Assert.Equal(OK, (await MoveStock(supervisor, part, giveBack, "return-cost")).StatusCode);
        Assert.Equal(NoContent, await Command(supervisor, path, "close", (await Current()) with { Reason = "Reviewed" }));
        Assert.Equal(OK, (await MoveStock(supervisor, part, giveBack, "return-cost")).StatusCode);
        var final = await Read();
        Assert.Equal(Conflict, (await MoveStock(supervisor, part, giveBack with { Version = final.Version })).StatusCode);
        Assert.True(final.Costs!.Final);
        Assert.Equal(20.5001m, Assert.Single(final.Costs.Labor).Entry.HourlyRate);
        Assert.Equal(new[] { new CostTotal("EUR", 30.75015m, 0, 30.75015m),
            new CostTotal("USD", 0, 21.6048m, 21.6048m) }, final.Costs.Totals);
        Assert.Equal(issued.Id, Assert.Single(final.Movements, m => m.Kind == "RETURN").IssueId);
        var ledger = await Ledger(manager, part);
        Assert.Equal(3.25m, ledger.Sum(m => m.Delta));
        Assert.Equal(ledger.Sum(m => m.Delta), ledger[0].Balance);
    }
}
