using System.Net;
using System.Net.Http.Json;
using FactoryMind.Application.Administration;
using FactoryMind.Application.Assets.Contracts;
using FactoryMind.Application.Incidents.Contracts;
using FactoryMind.Application.WorkOrders.Contracts;
using FactoryMind.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static System.Net.HttpStatusCode;

namespace FactoryMind.IntegrationTests;

public partial class AdministrationTests
{
    private static async Task<HttpStatusCode> Command(HttpClient user, string path, string action,
        WorkCommand command, string? key = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{path}/{action}")
        {
            Content = JsonContent.Create(command)
        };
        request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString());
        using var response = await user.SendAsync(request);
        return response.StatusCode;
    }

    private async Task<string> AssignedOrder(HttpClient supervisor, HttpClient tech, NewOrder input)
    {
        var draft = await Draft(supervisor, input);
        var path = $"{Orders}/{draft.Id}";
        var actor = (await tech.GetFromJsonAsync<Account>(Me))!.Id;
        Assert.Equal(NoContent, (await supervisor.PostAsJsonAsync(path + "/approve", new Approval(draft.Version))).StatusCode);
        var approved = (await supervisor.GetFromJsonAsync<OrderDetails>(path))!.Order;
        Assert.Equal(NoContent, (await supervisor.PostAsJsonAsync(path + "/assign", new AssignOrder(approved.Version, actor))).StatusCode);
        return path;
    }

    [Fact]
    public async Task ExecutionChecksVersionsPermissionsAndReceipts()
    {
        using var supervisor = await Client("Supervisor");
        using var tech = await Client("Technician");
        var path = await AssignedOrder(supervisor, tech, Corrective(await Machine("wo-start")));
        async Task<OrderDetails> Read() => (await tech.GetFromJsonAsync<OrderDetails>(path))!;
        var start = new WorkCommand((await Read()).Order.Version);
        Assert.Equal(BadRequest, (await tech.PostAsJsonAsync(path + "/start", start)).StatusCode);
        Assert.Equal(Forbidden, await Command(supervisor, path, "start", start));
        var retries = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Command(tech, path, "start", start, "retry")));
        Assert.All(retries, status => Assert.Equal(NoContent, status));
        var running = await Read();
        Assert.Single(running.History, e => e.Action == "START");
        Assert.Null(running.Execution.AssetConfirmed);
        Assert.Equal(Conflict, await Command(tech, path, "note", start with { Note = "stale" }));
        var current = new WorkCommand(running.Order.Version);
        Assert.Equal(Conflict, await Command(tech, path, "submit", current with { Summary = "early" }));
        Assert.Equal(Conflict, await Command(tech, path, "hold", current with { Reason = "parts" }, "retry"));
        Assert.Equal(BadRequest, await Command(tech, path, "hold", current, "pause"));
        Assert.Equal(NoContent, await Command(tech, path, "hold", current with { Reason = "parts" }, "pause"));
        var held = new WorkCommand((await Read()).Order.Version);
        Assert.Equal(Conflict, await Command(tech, path, "progress", held with { Progress = 50 }));
        Assert.Equal(NoContent, await Command(tech, path, "resume", held with { Reason = "ready" }));
    }

    [Fact]
    public async Task ClosureCommitFailureRollsBackAllEffectsAndAllowsSameKeyRetry()
    {
        using var supervisor = await Client("Supervisor");
        using var tech = await Client("Technician");
        using var op = await Client("Operator");
        var asset = await Machine("wo-close-fail");
        var report = await Submit(op, asset);
        var source = $"{Incidents}/{report.Report.Id}";
        Assert.Equal(NoContent, (await supervisor.PostAsJsonAsync(source + "/triage", Review(report.Version))).StatusCode);
        var path = await AssignedOrder(supervisor, tech, Corrective(asset, report.Report.Id));
        async Task<OrderDetails> Order() => (await supervisor.GetFromJsonAsync<OrderDetails>(path))!;
        async Task<IncidentDetails> Incident() => (await supervisor.GetFromJsonAsync<IncidentDetails>(source))!;
        async Task<AssetEvent[]> Maintenance() => (await supervisor.GetFromJsonAsync<AssetEvent[]>(
            $"{Sites}/{fixture.A}/assets/{asset}/history"))!;
        async Task<WorkCommand> Current() => new((await Order()).Order.Version);

        Assert.Equal(NoContent, await Command(tech, path, "start", await Current()));
        foreach (var check in (await Order()).Execution.Checklist.Where(c => c.Required))
            Assert.Equal(NoContent, await Command(tech, path, "check",
                (await Current()) with { ItemId = check.Id, Done = true }));
        Assert.Equal(NoContent, await Command(tech, path, "submit", (await Current()) with { Summary = "Repaired" }));
        Assert.Equal(NoContent, await Command(supervisor, path, "accept",
            (await Current()) with { Outcome = "Verified", RootCause = "Wear" }));

        var before = await Order();
        var resolved = await Incident();
        var history = await Maintenance();
        Assert.Equal("COMPLETED", before.Order.Status);
        Assert.Equal("RESOLVED", resolved.Report.Status);
        var close = new WorkCommand(before.Order.Version, Reason: "Inspection passed");
        const string key = "closure-retry";
        Task<HttpStatusCode> Close() => Command(supervisor, path, "close", close, key);
        await using var scope = fixture.Host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FactoryMindDbContext>();
        Task<int> Receipts() => db.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM "OrderReceipt"
            WHERE "WorkOrderId" = {before.Order.Id} AND "Key" = {key}
            """).SingleAsync();
        Assert.Equal(0, await Receipts());

        // Defer the failure until PostgreSQL commits the entire closure transaction.
        await db.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION fail_close_commit() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'Simulated closure commit failure'; END;
            $$;
            CREATE CONSTRAINT TRIGGER fail_close_commit AFTER INSERT ON "WorkOrderHistory"
            DEFERRABLE INITIALLY DEFERRED FOR EACH ROW WHEN (NEW."Action" = 'CLOSE')
            EXECUTE FUNCTION fail_close_commit();
            """);
        try
        {
            Assert.Equal(InternalServerError, await Close());
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync("""
                DROP TRIGGER fail_close_commit ON "WorkOrderHistory";
                DROP FUNCTION fail_close_commit();
                """);
        }

        var failed = await Order();
        var unchanged = await Incident();
        Assert.Equal(before.Order, failed.Order);
        Assert.Equal(before.History, failed.History);
        Assert.Equal(resolved.Report, unchanged.Report);
        Assert.Equal(resolved.Version, unchanged.Version);
        Assert.Equal(resolved.History, unchanged.History);
        Assert.Equal(history, await Maintenance());
        Assert.Equal(0, await Receipts());

        Assert.Equal(NoContent, await Close());
        Assert.Equal(1, await Receipts());
        Assert.Equal(NoContent, await Close()); // Replay the committed request.
        var closed = await Order();
        var incident = await Incident();
        var events = await Maintenance();
        Assert.Equal("CLOSED", closed.Order.Status);
        Assert.Equal("CLOSED", incident.Report.Status);
        Assert.Single(closed.History, e => e.Action == "CLOSE");
        Assert.Single(incident.History, e => e.Action == "ORDER_CLOSED" && e.WorkOrderId == before.Order.Id);
        Assert.Equal(history.Length + 1, events.Length);
        Assert.Single(events, e => e.Reason.StartsWith($"Closed {before.Order.Code}", StringComparison.Ordinal));
        Assert.Equal(1, await Receipts());
    }

    [Fact]
    public async Task SiblingOrdersSerializeLaborMergeDowntimeAndResolveTogether()
    {
        using var supervisor = await Client("Supervisor");
        using var tech = await Client("Technician");
        using var op = await Client("Operator");
        var asset = await Machine("wo-finish");
        var incident = await Submit(op, asset);
        var source = $"{Incidents}/{incident.Report.Id}";
        Assert.Equal(NoContent, (await supervisor.PostAsJsonAsync(source + "/triage", Review(incident.Version))).StatusCode);
        var input = Corrective(asset, incident.Report.Id);
        var a = await AssignedOrder(supervisor, tech, input);
        var b = await AssignedOrder(supervisor, tech, input);
        async Task<OrderDetails> Read(string path) => (await supervisor.GetFromJsonAsync<OrderDetails>(path))!;
        async Task<string> Status() => (await op.GetFromJsonAsync<IncidentDetails>(source))!.Report.Status;
        async Task<WorkCommand> Current(string path) => new((await Read(path)).Order.Version);
        async Task SubmitWork(string path)
        {
            foreach (var check in (await Read(path)).Execution.Checklist.Where(c => c.Required))
                Assert.Equal(NoContent, await Command(tech, path, "check", (await Current(path)) with { ItemId = check.Id, Done = true }));
            Assert.Equal(NoContent, await Command(tech, path, "submit", (await Current(path)) with { Summary = "Repaired" }));
        }
        foreach (var path in new[] { a, b })
            Assert.Equal(NoContent, await Command(tech, path, "start", await Current(path)));
        async Task<WorkCommand> Time(string path) => (await Current(path)) with
            { Start = "2024-02-01T08:00:00+07:00", End = "2024-02-01T02:00:00Z" };
        var labor = await Task.WhenAll(new[] { a, b }.Select(async path => await Command(tech, path, "labor", await Time(path))));
        Assert.Single(labor, status => status == NoContent);
        Assert.Single(labor, status => status == Conflict);
        foreach (var path in new[] { a, b })
        {
            Assert.Equal(NoContent, await Command(tech, path, "downtime", await Time(path)));
            Assert.Equal(Conflict, await Command(tech, path, "downtime", await Time(path)));
            await SubmitWork(path);
            Assert.Equal(new TimeTotals(0, 0), (await Read(path)).Execution.Confirmed);
        }
        Assert.Equal(NoContent, await Command(supervisor, a, "reject", (await Current(a)) with { Reason = "Retest" }));
        Assert.All((await Read(a)).Execution.Checklist, c => Assert.False(c.Done));
        Assert.Equal(NoContent, await Command(tech, a, "start", await Current(a)));
        await SubmitWork(a);
        async Task Accept(string path) => Assert.Equal(NoContent, await Command(supervisor, path, "accept",
            (await Current(path)) with { Outcome = "Fixed", RootCause = "Wear" }));
        await Accept(a);
        Assert.Equal("LINKED_TO_WORK_ORDER", await Status());
        await Accept(b);
        Assert.Equal("RESOLVED", await Status());
        Assert.Equal(new TimeTotals(3600, 3600), (await Read(a)).Execution.AssetConfirmed);
        await Task.WhenAll(new[] { a, b }.Select(async path =>
            Assert.Equal(NoContent, await Command(supervisor, path, "close", (await Current(path)) with { Reason = "Verified" }))));
        Assert.Equal("CLOSED", await Status());
        Assert.Equal(Conflict, await Command(tech, a, "start", await Current(a)));
    }
}
