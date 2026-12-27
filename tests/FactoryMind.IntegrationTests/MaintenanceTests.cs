using System.Net.Http.Json;
using FactoryMind.Application.Assets.Contracts;
using FactoryMind.Application.Maintenance.Contracts;
using FactoryMind.Application.WorkOrders.Contracts;
using FactoryMind.Infrastructure;
using FactoryMind.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;
using static System.Net.HttpStatusCode;

namespace FactoryMind.IntegrationTests;

public partial class AdministrationTests
{
    private string PlansPath => $"{Sites}/{fixture.A}/maintenance";
    private static PlanInput Preventive(Guid asset) => new(asset, "Inspect drive", new(2025, 1, 31),
        "Monthly", 1, "Asia/Ho_Chi_Minh", 1, ["Check belt", "Verify tension"], true);

    private sealed class TestClock : TimeProvider
    {
        public DateTimeOffset Now = new(2025, 1, 30, 17, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private ServiceProvider Scheduler(TestClock clock) => new ServiceCollection()
        .AddInfrastructure(fixture.Host.Services.GetRequiredService<IConfiguration>())
        .AddSingleton<TimeProvider>(clock).BuildServiceProvider(validateScopes: true);

    private static async Task<bool> Tick(ServiceProvider host, CancellationToken cancellation = default)
    {
        await using var scope = host.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IGeneration>().RunNext(cancellation);
    }

    [Fact]
    public async Task PlansRequireLocalSupervisorValidScheduleAndActiveAsset()
    {
        using var supervisor = await Client("Supervisor");
        using var tech = await Client("Technician");
        using var other = await Client("Other");
        var input = Preventive(await Machine("pm-scope")) with { Active = false };
        Assert.Equal(Forbidden, (await tech.PostAsJsonAsync(PlansPath, input)).StatusCode);
        Assert.Equal(NotFound, (await other.GetAsync(PlansPath + "?month=2025-01-01")).StatusCode);
        var foreign = await Machine("pm-foreign", true);
        Assert.Equal(NotFound, (await supervisor.PostAsJsonAsync(PlansPath, input with { AssetId = foreign })).StatusCode);
        foreach (var invalid in new[] { input with { Interval = 0 }, input with { TimeZone = "Invalid/Zone" },
            input with { Frequency = "Hourly" }, input with { DueDays = -1 }, input with { Checklist = ["A", " a "] } })
            Assert.Equal(BadRequest, (await supervisor.PostAsJsonAsync(PlansPath, invalid)).StatusCode);
        var id = await Create(supervisor, PlansPath, input);
        Assert.Equal(NotFound, (await other.GetAsync($"{PlansPath}/{id}/history")).StatusCode);
        Assert.Equal(Conflict, (await supervisor.PutAsJsonAsync($"{PlansPath}/{id}", input)).StatusCode);
        var calendar = await supervisor.GetFromJsonAsync<MaintenanceMonth>($"{PlansPath}?month=2025-01-01&assetId={input.AssetId}");
        Assert.Empty(calendar!.Entries);
        Assert.False(Assert.Single(calendar.Plans).Settings.Active);
        using var manager = await Client("Manager");
        var path = $"{Sites}/{fixture.A}/assets/{input.AssetId}";
        foreach (var status in new[] { "Stopped", "Retired" })
        {
            var current = (await manager.GetFromJsonAsync<AssetInfo>(path))!;
            Assert.Equal(NoContent, (await manager.PostAsJsonAsync(path + "/status",
                new ChangeStatus(status, "Decommission", current.Version))).StatusCode);
        }
        Assert.Equal(Conflict, (await supervisor.PostAsJsonAsync(PlansPath, input with { Active = true })).StatusCode);
        Assert.Equal(Conflict, (await supervisor.PutAsJsonAsync($"{PlansPath}/{id}",
            calendar.Plans[0].Settings with { Active = true })).StatusCode);
    }

    [Fact]
    public async Task ConcurrentWorkersRestartPauseResumeAndKeepSnapshots()
    {
        using var supervisor = await Client("Supervisor");
        var input = Preventive(await Machine("pm-race"));
        var id = await Create(supervisor, PlansPath, input);
        var clock = new TestClock();
        await using var host = Scheduler(clock);
        await using var scope = host.CreateAsyncScope();
        var plans = scope.ServiceProvider.GetRequiredService<IPlans>();
        var actor = (await supervisor.GetFromJsonAsync<FactoryMind.Application.Administration.Account>(Me))!.Id;
        var access = new OrderScope(actor, fixture.A);
        Task<MaintenanceMonth> Month(int number) => plans.Month(access, new DateOnly(2025, number, 1), input.AssetId);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Tick(host, new CancellationToken(true)));
        clock.Now = clock.Now.AddSeconds(-1);
        Assert.False(await Tick(host));
        clock.Now = clock.Now.AddSeconds(1);
        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Tick(host)));
        Assert.Single(results, r => r);
        var january = await Month(1);
        var entry = Assert.Single(january.Entries);
        Assert.Equal("DRAFT", entry.Status);
        Assert.Equal("Upcoming", entry.Indicator);
        Assert.Equal(new DateTimeOffset(2025, 2, 1, 17, 0, 0, TimeSpan.Zero).AddTicks(-10), entry.DueAt);
        var settings = Assert.Single(january.Plans).Settings;
        var paused = await plans.Save(access, id, settings with { Active = false });
        clock.Now = clock.Now.AddDays(40);
        Assert.False(await Tick(host));
        Assert.Equal("Overdue", Assert.Single((await Month(1)).Entries).Indicator);
        Assert.Empty((await Month(2)).Entries);
        var resumed = await plans.Save(access, id, paused.Settings with { Active = true, Title = "New title", Checklist = ["Oil"] });
        Assert.Equal(new DateOnly(2025, 3, 31), resumed.Next);
        Assert.Equal(3, (await plans.History(access, id)).Length);
        Assert.Equal(input.Title, Assert.Single((await Month(1)).Entries).Title);
        var order = (await supervisor.GetFromJsonAsync<OrderDetails>($"{Orders}/{entry.OrderId}"))!;
        Assert.Equal(id, order.Order.Schedule!.PlanId);
        Assert.Equal(input.Start, order.Order.Schedule.Day);
        Assert.Equal(input.Checklist, order.Execution.Checklist.Select(c => c.Label));
        Assert.All(order.Execution.Checklist, c => Assert.True(c.Required));
        var asset = await supervisor.GetFromJsonAsync<AssetInfo>($"{Sites}/{fixture.A}/assets/{input.AssetId}");
        Assert.Equal("Operational", asset!.Status);
        clock.Now = new DateTimeOffset(2025, 5, 1, 0, 0, 0, TimeSpan.Zero);
        await using var restarted = Scheduler(clock);
        Assert.True(await Tick(restarted));
        Assert.True(await Tick(restarted));
        Assert.False(await Tick(restarted));
        Assert.Equal("DRAFT", Assert.Single((await Month(3)).Entries).Status);
        Assert.Equal("DRAFT", Assert.Single((await Month(4)).Entries).Status);
        await plans.Save(access, id, resumed.Settings with { Active = false });
    }

    [Fact]
    public async Task DeferredFailureRollsBackOrderAndOccurrenceAndBoundsRetries()
    {
        using var supervisor = await Client("Supervisor");
        var input = Preventive(await Machine("pm-fail")) with { Start = new DateOnly(2024, 1, 31) };
        var id = await Create(supervisor, PlansPath, input);
        var clock = new TestClock { Now = new DateTimeOffset(2024, 1, 31, 0, 0, 0, TimeSpan.Zero) };
        await using var host = Scheduler(clock);
        await using var scope = fixture.Host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FactoryMindDbContext>();
        Task<int> CountOrders() => db.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM "WorkOrder" WHERE "AssetId" = {input.AssetId}
            """).SingleAsync();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION fail_pm() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'Forced commit failure'; END; $$;
            CREATE CONSTRAINT TRIGGER fail_pm AFTER INSERT ON "MaintenanceOccurrence"
            DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION fail_pm();
            """);
        try
        {
            for (int i = 0; i < 4; i++)
            {
                await Assert.ThrowsAsync<PostgresException>(() => Tick(host));
                Assert.False(await Tick(host));
                clock.Now = clock.Now.AddMinutes(1 << i);
            }
            Assert.False(await Tick(host));
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync("""
                DROP TRIGGER fail_pm ON "MaintenanceOccurrence";
                DROP FUNCTION fail_pm();
                """);
        }
        Assert.Equal(0, await CountOrders());
        var month = (await supervisor.GetFromJsonAsync<MaintenanceMonth>($"{PlansPath}?month=2024-01-01&assetId={input.AssetId}"))!;
        Assert.Null(Assert.Single(month.Entries).OrderId);
        var plan = Assert.Single(month.Plans);
        Assert.Equal(4, plan.Attempts);
        Assert.Equal(input.Start, plan.Next);
        Assert.Equal(OK, (await supervisor.PutAsJsonAsync($"{PlansPath}/{id}", plan.Settings)).StatusCode);
        await using var restarted = Scheduler(clock);
        Assert.True(await Tick(restarted));
        Assert.False(await Tick(restarted));
        Assert.Equal(1, await CountOrders());
        var refreshed = (await supervisor.GetFromJsonAsync<MaintenanceMonth>($"{PlansPath}?month=2024-01-01&assetId={input.AssetId}"))!;
        Assert.NotNull(Assert.Single(refreshed.Entries).OrderId);
        Assert.Equal(OK, (await supervisor.PutAsJsonAsync($"{PlansPath}/{id}",
            Assert.Single(refreshed.Plans).Settings with { Active = false })).StatusCode);
    }
}
