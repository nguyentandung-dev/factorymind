using System.Net.Http.Json;
using FactoryMind.Application.Administration;
using FactoryMind.Application.Assets.Contracts;
using FactoryMind.Application.Incidents.Contracts;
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
    private string Orders => $"{Sites}/{fixture.A}/work-orders";
    private static NewOrder Corrective(Guid asset, Guid? incident = null) =>
        new(asset, "Inspect pump", "Locate the leak", "High", DateTimeOffset.UtcNow.AddDays(1).ToString("O"), incident);

    private async Task<HttpResponseMessage> SendOrder(HttpClient user, NewOrder input, string? key, string? path = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path ?? Orders) { Content = JsonContent.Create(input) };
        if (key != null) request.Headers.Add("Idempotency-Key", key);
        return await user.SendAsync(request);
    }

    private async Task<OrderInfo> Draft(HttpClient user, NewOrder input)
    {
        var response = await SendOrder(user, input, Guid.NewGuid().ToString());
        Assert.Equal(System.Net.HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OrderInfo>())!;
    }

    private async Task<Guid> AddTech(HttpClient admin, string username, Guid factory) =>
        await Create(admin, Users, new { username, fixture.Password, profile = new Profile(username, username + "@example.invalid"),
            access = new[] { new Assignment("Technician", factory) } });

    [Fact]
    public async Task IncidentFiltersShareVisibilityAndKeepPagesStableAcrossNewReports()
    {
        using var op = await Client("Operator");
        using var supervisor = await Client("Supervisor");
        var asset = await Machine("wo-find");
        var input = ReportFor(asset) with { DetectedAt = "2024-03-02T01:00:00+07:00" };
        var first = await Create(op, Incidents, input);
        var second = await Create(op, Incidents, input);
        var path = $"{Incidents}?assetId={asset}&from=2024-03-01&to=2024-03-01&q=leAk&size=1";
        var results = (await supervisor.GetFromJsonAsync<IncidentPage>(path))!;
        Assert.Equal(2, results.Total);
        Assert.Equal(second, results.Items.Single().Id);
        await Create(op, Incidents, input);
        var page = await supervisor.GetFromJsonAsync<IncidentPage>(
            path + "&page=2&asOf=" + Uri.EscapeDataString(results.AsOf.ToString("O")));
        Assert.Equal(first, page!.Items.Single().Id);
        Assert.Equal(2, page.Total);
        var item = (await supervisor.GetFromJsonAsync<IncidentDetails>($"{Incidents}/{first}"))!;
        Assert.Equal(NoContent, (await supervisor.PostAsJsonAsync($"{Incidents}/{first}/triage", Review(item.Version))).StatusCode);
        var filtered = await op.GetFromJsonAsync<IncidentPage>(path + "&status=TRIAGED&priority=High");
        Assert.Equal(first, Assert.Single(filtered!.Items).Id);
        Assert.Empty((await op.GetFromJsonAsync<IncidentPage>(path + "&priority=Low"))!.Items);
        Assert.Contains((await op.GetFromJsonAsync<ReportedAsset[]>(Incidents + "/assets"))!, a => a.Id == asset);
        foreach (var query in new[] { "priority=INVALID", "from=2025-01-02&to=2025-01-01", "page=0", "size=101" })
            Assert.Equal(BadRequest, (await op.GetAsync(Incidents + "?" + query)).StatusCode);
        using var outside = await Client("Locked");
        Assert.Equal(NotFound, (await outside.GetAsync(Incidents + "/assets")).StatusCode);
        Assert.Equal(NotFound, (await outside.GetAsync(path)).StatusCode);
    }

    [Fact]
    public async Task ConcurrentRetriesLinkExactlyOnceAndDifferentKeysPermitAdditionalWork()
    {
        using var op = await Client("Operator");
        using var supervisor = await Client("Supervisor");
        var asset = await Machine("wo-link");
        var incident = await Submit(op, asset);
        var path = $"{Incidents}/{incident.Report.Id}";
        var input = Corrective(asset, incident.Report.Id);
        const string key = "first-inspection";
        Assert.Equal(Conflict, (await SendOrder(supervisor, input, key)).StatusCode);
        Assert.Equal(NoContent, (await supervisor.PostAsJsonAsync(path + "/triage", Review(incident.Version))).StatusCode);
        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => SendOrder(supervisor, input, key)));
        Assert.Single(results, r => r.StatusCode == System.Net.HttpStatusCode.Created);
        Assert.Equal(3, results.Count(r => r.StatusCode == OK));
        var drafts = await Task.WhenAll(results.Select(r => r.Content.ReadFromJsonAsync<OrderInfo>()));
        var first = drafts[0]!;
        Assert.All(drafts, d => Assert.Equal(first.Id, d!.Id));
        Assert.Equal("DRAFT", first.Status);
        Assert.Equal(incident.Report.Code, first.IncidentCode);
        Assert.Equal(Conflict, (await SendOrder(supervisor, input with { Priority = "Low" }, key)).StatusCode);
        var linked = (await op.GetFromJsonAsync<IncidentDetails>(path))!;
        Assert.Equal("LINKED_TO_WORK_ORDER", linked.Report.Status);
        Assert.Equal(first.Id, Assert.Single(linked.History, e => e.Action == "LINK").WorkOrderId);
        Assert.Equal(Conflict, (await supervisor.PostAsJsonAsync(path + "/disposition",
            new DispositionInput(linked.Version, "REJECTED", "Too late"))).StatusCode);
        var details = await supervisor.GetFromJsonAsync<OrderDetails>($"{Orders}/{first.Id}");
        Assert.Equal("CREATE", Assert.Single(details!.History).Action);
        var extra = await Draft(supervisor, input);
        Assert.NotEqual(first.Id, extra.Id);
        var after = (await supervisor.GetFromJsonAsync<IncidentDetails>(path))!;
        Assert.Equal(2, after.History.Count(e => e.Action == "LINK"));
        Assert.Equal(incident.Report.Id, Assert.Single((await op.GetFromJsonAsync<IncidentPage>(
            Incidents + "?q=" + extra.Code))!.Items).Id);
        Assert.Equal(Forbidden, (await op.GetAsync($"{Orders}/{first.Id}")).StatusCode);
        Assert.Equal("Operational", (await op.GetFromJsonAsync<AssetInfo>($"{Sites}/{fixture.A}/assets/{asset}"))!.Status);
    }

    [Fact]
    public async Task InvalidDraftReferencesAndKeysLeaveNoLinks()
    {
        using var supervisor = await Client("Supervisor");
        using var op = await Client("Operator");
        var asset = await Machine("wo-ref");
        var input = Corrective(asset);
        foreach (var key in new[] { null, "invalid key", new string('x', 129) })
            Assert.Equal(BadRequest, (await SendOrder(supervisor, input, key)).StatusCode);
        foreach (var invalid in new[] { input with { DueAt = "2020-01-01T00:00:00Z" },
            input with { Priority = "P9" }, input with { Title = " " }, input with { DueAt = "2030-01-01" } })
            Assert.Equal(BadRequest, (await SendOrder(supervisor, invalid, "invalid-fields")).StatusCode);
        var incident = await Submit(op, await Machine("wo-other"));
        var url = $"{Incidents}/{incident.Report.Id}";
        Assert.Equal(NoContent, (await supervisor.PostAsJsonAsync(url + "/triage", Review(incident.Version))).StatusCode);
        Assert.Equal(NotFound, (await SendOrder(supervisor, input with { IncidentId = incident.Report.Id }, "mismatch")).StatusCode);
        Assert.Equal("TRIAGED", (await op.GetFromJsonAsync<IncidentDetails>(url))!.Report.Status);
        var foreign = await Machine("wo-foreign", true);
        using var outside = await Client("Locked");
        var other = await Submit(outside, foreign, $"{Sites}/{fixture.B}/incidents");
        Assert.Equal(NotFound, (await SendOrder(supervisor, input with { IncidentId = other.Report.Id }, "cross")).StatusCode);
        Assert.Equal(NotFound, (await SendOrder(supervisor, Corrective(foreign), "foreign")).StatusCode);
        Assert.Equal(NotFound, (await SendOrder(supervisor, Corrective(foreign), "foreign", $"{Sites}/{fixture.B}/work-orders")).StatusCode);
    }

    [Fact]
    public async Task FailureAtCommitRollsBackDraftLinkHistoryAndKey()
    {
        using var supervisor = await Client("Supervisor");
        using var op = await Client("Operator");
        var asset = await Machine("wo-rollback");
        var incident = await Submit(op, asset);
        var url = $"{Incidents}/{incident.Report.Id}";
        Assert.Equal(NoContent, (await supervisor.PostAsJsonAsync(url + "/triage", Review(incident.Version))).StatusCode);
        var before = (await supervisor.GetFromJsonAsync<IncidentDetails>(url))!;
        var input = Corrective(asset, incident.Report.Id);
        await using var scope = fixture.Host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FactoryMindDbContext>();
        // The fixture owns a disposable PostgreSQL database. Fail after all writes have reached it.
        await db.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION fail_order_commit() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'Simulated audit failure'; END;
            $$;
            CREATE CONSTRAINT TRIGGER fail_order_commit AFTER INSERT ON "WorkOrderHistory"
            DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION fail_order_commit();
            """);
        try
        {
            Assert.Equal(InternalServerError, (await SendOrder(supervisor, input, "rollback-test")).StatusCode);
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync("""
                DROP TRIGGER fail_order_commit ON "WorkOrderHistory";
                DROP FUNCTION fail_order_commit();
                """);
        }
        var after = (await supervisor.GetFromJsonAsync<IncidentDetails>(url))!;
        Assert.Equal(before.Version, after.Version);
        Assert.Equal("TRIAGED", after.Report.Status);
        Assert.Equal(before.History, after.History);
        Assert.Equal(System.Net.HttpStatusCode.Created, (await SendOrder(supervisor, input, "rollback-test")).StatusCode);
    }

    [Fact]
    public async Task StandaloneReplayAndGrantRevocationDoNotExposeOrders()
    {
        using var admin = await Client("Admin");
        using var supervisor = await Client("Supervisor");
        var technician = await AddTech(admin, "MovedTech", fixture.A);
        using var assigned = await Client("MovedTech");
        var input = Corrective(await Machine("wo-move"));
        var created = await SendOrder(supervisor, input, "standalone");
        Assert.Equal(System.Net.HttpStatusCode.Created, created.StatusCode);
        var draft = (await created.Content.ReadFromJsonAsync<OrderInfo>())!;
        var url = $"{Orders}/{draft.Id}";
        Assert.Null(draft.IncidentId);
        Assert.Equal(NoContent, (await supervisor.PostAsJsonAsync(url + "/approve", new Approval(draft.Version))).StatusCode);
        var approved = (await supervisor.GetFromJsonAsync<OrderDetails>(url))!.Order;
        Assert.Equal(NoContent, (await supervisor.PostAsJsonAsync(url + "/assign", new AssignOrder(approved.Version, technician))).StatusCode);
        Assert.Equal(OK, (await assigned.GetAsync(url)).StatusCode);
        var replay = await SendOrder(supervisor, input, "standalone");
        Assert.Equal(OK, replay.StatusCode);
        Assert.Equal(draft.Id, (await replay.Content.ReadFromJsonAsync<OrderInfo>())!.Id);
        Assert.Equal(3, (await supervisor.GetFromJsonAsync<OrderDetails>(url))!.History.Length);
        Assert.Equal(NoContent, (await admin.PutAsJsonAsync($"{Users}/{technician}/access",
            new[] { new Assignment("Technician", fixture.B) })).StatusCode);
        Assert.Equal(Unauthorized, (await assigned.GetAsync(url)).StatusCode);
        using var moved = await Client("MovedTech");
        Assert.Equal(NotFound, (await moved.GetAsync(url)).StatusCode);
        Assert.Equal(NotFound, (await moved.GetAsync($"{Sites}/{fixture.B}/work-orders/{draft.Id}")).StatusCode);
        Assert.DoesNotContain((await supervisor.GetFromJsonAsync<Technician[]>(Orders + "/technicians"))!,
            t => t.Id == technician);
    }

    [Theory]
    [InlineData("Admin")]
    [InlineData("Technician")]
    [InlineData("Manager")]
    [InlineData("Operator")]
    [InlineData("Dual")]
    public async Task NoImplicitSupervisorPrivileges(string role)
    {
        using var actor = await Client(role);
        var denied = role == "Admin" ? NotFound : Forbidden;
        var path = Orders + "/" + Guid.NewGuid();
        Assert.Equal(denied, (await SendOrder(actor, Corrective(Guid.NewGuid()), "noop")).StatusCode);
        Assert.Equal(denied, (await actor.GetAsync(Orders + "/technicians")).StatusCode);
        Assert.Equal(denied, (await actor.PostAsJsonAsync(path + "/approve", new Approval(Guid.NewGuid()))).StatusCode);
        Assert.Equal(denied, (await actor.PostAsJsonAsync(path + "/assign", new AssignOrder(Guid.NewGuid(), Guid.NewGuid()))).StatusCode);
        if (role != "Technician") Assert.Equal(denied, (await actor.GetAsync(Orders)).StatusCode);
    }

    [Fact]
    public async Task AssignmentRequiresActiveLocalTechnicianAndCurrentVersion()
    {
        using var admin = await Client("Admin");
        using var supervisor = await Client("Supervisor");
        using var tech = await Client("Technician");
        var local = (await tech.GetFromJsonAsync<Account>(Me))!.Id;
        var other = await AddTech(admin, "NewTech", fixture.A);
        var disabled = await AddTech(admin, "DisabledTech", fixture.A);
        var foreign = await AddTech(admin, "FarTech", fixture.B);
        Assert.Equal(NoContent, (await admin.PostAsync($"{Users}/{disabled}/disable", null)).StatusCode);
        var roster = (await supervisor.GetFromJsonAsync<Technician[]>(Orders + "/technicians"))!;
        Assert.Contains(roster, t => t.Id == local);
        Assert.DoesNotContain(roster, t => t.Id == foreign || t.Id == disabled);
        var input = Corrective(await Machine("wo-assign"));
        var draft = await Draft(supervisor, input);
        var path = $"{Orders}/{draft.Id}";
        async Task<OrderDetails> Read() => (await supervisor.GetFromJsonAsync<OrderDetails>(path))!;
        Task<HttpResponseMessage> Assign(Guid version, Guid target, string? reason = null) =>
            supervisor.PostAsJsonAsync(path + "/assign", new AssignOrder(version, target, reason));
        Assert.Equal(NotFound, (await tech.GetAsync(path)).StatusCode);
        Assert.Equal(Conflict, (await Assign(draft.Version, local)).StatusCode);
        var approvals = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
            supervisor.PostAsJsonAsync(path + "/approve", new Approval(draft.Version))));
        Assert.Single(approvals, r => r.StatusCode == NoContent);
        Assert.Single(approvals, r => r.StatusCode == Conflict);
        var approved = (await Read()).Order;
        Assert.Equal("APPROVED", approved.Status);
        Assert.Equal(Conflict, (await Assign(draft.Version, local)).StatusCode);
        var wrongRole = (await supervisor.GetFromJsonAsync<Account>(Me))!.Id;
        foreach (var target in new[] { foreign, disabled, wrongRole, Guid.NewGuid() })
            Assert.Equal(NotFound, (await Assign(approved.Version, target)).StatusCode);
        var results = await Task.WhenAll(Assign(approved.Version, local), Assign(approved.Version, other));
        Assert.Single(results, r => r.StatusCode == NoContent);
        Assert.Single(results, r => r.StatusCode == Conflict);
        var assigned = (await Read()).Order;
        Assert.Equal("ASSIGNED", assigned.Status);
        using var second = await Client("NewTech");
        var winner = assigned.TechnicianId == local ? tech : second;
        var loser = winner == tech ? second : tech;
        var next = winner == tech ? other : local;
        Assert.Contains((await winner.GetFromJsonAsync<Page<OrderInfo>>(Orders + "?mine=true"))!.Items, o => o.Id == draft.Id);
        Assert.Equal(NotFound, (await loser.GetAsync(path)).StatusCode);
        Assert.Equal(BadRequest, (await Assign(assigned.Version, next)).StatusCode);
        Assert.Equal(NoContent, (await Assign(assigned.Version, next, "Shift handover")).StatusCode);
        Assert.Equal(NotFound, (await winner.GetAsync(path)).StatusCode);
        Assert.Equal(OK, (await loser.GetAsync(path)).StatusCode);
        var history = (await Read()).History;
        Assert.Equal(4, history.Length);
        Assert.Equal("REASSIGN", history[0].Action);
        Assert.Equal("Shift handover", history[0].Reason);
        Assert.Equal(assigned.TechnicianId, history[0].PreviousId);
        Assert.Equal(next, history[0].TechnicianId);
        Assert.All(history, h => { Assert.Equal("Supervisor", h.Actor); Assert.Equal(TimeSpan.Zero, h.At.Offset); });
        Assert.Equal("Operational", (await supervisor.GetFromJsonAsync<AssetInfo>($"{Sites}/{fixture.A}/assets/{draft.AssetId}"))!.Status);
        await using var scope = fixture.Host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FactoryMindDbContext>();
        var error = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"""DELETE FROM "WorkOrderHistory" WHERE "WorkOrderId" = {draft.Id}"""));
        Assert.Equal("P0001", error.SqlState);
    }
}
