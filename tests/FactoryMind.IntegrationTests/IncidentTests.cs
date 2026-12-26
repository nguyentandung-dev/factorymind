using System.Net.Http.Headers;
using System.Net.Http.Json;
using FactoryMind.Application.Administration;
using FactoryMind.Application.Assets.Contracts;
using FactoryMind.Application.Incidents.Contracts;
using FactoryMind.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SkiaSharp;
using Xunit;
using static System.Net.HttpStatusCode;

namespace FactoryMind.IntegrationTests;

public partial class AdministrationTests
{
    private string Incidents => $"{Sites}/{fixture.A}/incidents";
    private static ReportInput ReportFor(Guid asset) =>
        new(asset, "Hydraulic leak", DateTimeOffset.UtcNow.AddMinutes(-10).ToString("O"), true);

    private static TriageInput Review(Guid version) =>
        new(version, "Mechanical", "High", "Inspect the seal", DateTimeOffset.UtcNow.AddHours(2).ToString("O"));

    private async Task<Guid> Machine(string code, bool other = false)
    {
        var (path, input) = await SetupAsset(code, other);
        using var manager = await Client(other ? "Other" : "Manager");
        return await Create(manager, path, input);
    }

    private async Task<IncidentDetails> Submit(HttpClient client, Guid asset, string? path = null)
    {
        path ??= Incidents;
        var id = await Create(client, path, ReportFor(asset));
        return (await client.GetFromJsonAsync<IncidentDetails>($"{path}/{id}"))!;
    }

    [Theory]
    [InlineData("Manager")]
    [InlineData("Technician")]
    [InlineData("Admin")]
    [InlineData("Dual")]
    public async Task NoImplicitIncidentAccess(string role)
    {
        using var client = await Client(role);
        var expected = role == "Admin" ? NotFound : Forbidden;
        Assert.Equal(expected, (await client.GetAsync(Incidents)).StatusCode);
        Assert.Equal(expected, (await client.PostAsJsonAsync(Incidents, ReportFor(Guid.NewGuid()))).StatusCode);
        Assert.Equal(expected, (await client.PostAsJsonAsync($"{Incidents}/{Guid.NewGuid()}/triage", Review(Guid.NewGuid()))).StatusCode);
    }

    [Fact]
    public async Task ExplicitFactoryAndOwnershipApplyToEveryReadAndDecision()
    {
        using var anonymous = fixture.Host.CreateClient();
        Assert.Equal(Unauthorized, (await anonymous.GetAsync(Incidents)).StatusCode);
        var path = $"{Sites}/{fixture.B}/incidents";
        var machine = await Machine("inc-site", true);
        using var owner = await Client("Locked");
        using var peer = await Client("Dual");
        using var supervisor = await Client("Supervisor");
        using var op = await Client("Operator");
        Assert.Equal(NotFound, (await op.PostAsJsonAsync(Incidents, ReportFor(machine))).StatusCode);
        Assert.Equal(NotFound, (await op.PostAsJsonAsync(path, ReportFor(machine))).StatusCode);
        var report = await Submit(owner, machine, path);
        var id = report.Report.Id;
        Assert.Empty((await peer.GetFromJsonAsync<Page<IncidentSummary>>(path))!.Items);
        Assert.Equal(NotFound, (await peer.GetAsync($"{path}/{id}")).StatusCode);
        Assert.Equal(NotFound, (await supervisor.GetAsync($"{path}/{id}")).StatusCode);
        Assert.Equal(NotFound, (await supervisor.GetAsync($"{Incidents}/{id}")).StatusCode);
        Assert.Equal(NotFound, (await supervisor.PostAsJsonAsync($"{Incidents}/{id}/triage", Review(report.Version))).StatusCode);
        Assert.Equal(Forbidden, (await peer.PostAsJsonAsync($"{path}/{id}/triage", Review(report.Version))).StatusCode);
        var own = await Submit(peer, machine, path);
        Assert.NotEqual(report.Report.Code, own.Report.Code);
        Assert.Equal(own.Report.Id, Assert.Single((await peer.GetFromJsonAsync<Page<IncidentSummary>>(path))!.Items).Id);
    }

    [Fact]
    public async Task ReportValidatesInputAndAssetWithoutChangingEquipment()
    {
        var asset = await Machine("inc-active");
        using var op = await Client("Operator");
        using var supervisor = await Client("Supervisor");
        using var manager = await Client("Manager");
        var input = ReportFor(asset);
        foreach (var invalid in new[] { input with { Description = " " }, input with { ProductionStopped = null },
            input with { DetectedAt = "2020-01-01T01:00:00" }, input with { DetectedAt = DateTimeOffset.UtcNow.AddDays(1).ToString("O") } })
            Assert.Equal(BadRequest, (await op.PostAsJsonAsync(Incidents, invalid)).StatusCode);
        Assert.Equal(BadRequest, (await op.PostAsJsonAsync(Incidents, new
            { input.AssetId, input.Description, input.DetectedAt, input.ProductionStopped, status = "CLOSED" })).StatusCode);
        Assert.Equal(Forbidden, (await supervisor.PostAsJsonAsync(Incidents, input)).StatusCode);
        var item = await Submit(op, asset);
        Assert.StartsWith("INC-", item.Report.Code);
        Assert.Equal("REPORTED", item.Report.Status);
        Assert.Equal("Operator", Assert.Single(item.History).Actor);
        Assert.True(item.Report.ProductionStopped);
        Assert.Equal(TimeSpan.Zero, item.Report.DetectedAt.Offset);
        var url = $"{Sites}/{fixture.A}/assets/{asset}";
        foreach (var next in new[] { "Stopped", "Retired" })
        {
            var current = (await manager.GetFromJsonAsync<AssetInfo>(url))!;
            Assert.Equal(next == "Stopped" ? "Operational" : "Stopped", current.Status);
            Assert.Equal(NoContent, (await manager.PostAsJsonAsync(url + "/status",
                new ChangeStatus(next, "End of service", current.Version))).StatusCode);
        }
        Assert.Equal(Conflict, (await op.PostAsJsonAsync(Incidents, input)).StatusCode);
        Assert.Equal(OK, (await op.GetAsync($"{Incidents}/{item.Report.Id}")).StatusCode);
    }

    [Fact]
    public async Task TriageIsManualVersionedAndHistoryIsImmutable()
    {
        using var op = await Client("Operator");
        using var supervisor = await Client("Supervisor");
        var item = await Submit(op, await Machine("inc-triage"));
        var path = $"{Incidents}/{item.Report.Id}";
        var input = Review(item.Version);
        Assert.Equal(Forbidden, (await op.PostAsJsonAsync(path + "/triage", input)).StatusCode);
        foreach (var invalid in new[] { input with { Priority = "P0" }, input with { Category = " " },
            input with { Notes = "" }, input with { SlaTarget = item.Report.DetectedAt.ToString("O") } })
            Assert.Equal(BadRequest, (await supervisor.PostAsJsonAsync(path + "/triage", invalid)).StatusCode);
        var results = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => supervisor.PostAsJsonAsync(path + "/triage", input)));
        Assert.Single(results, r => r.StatusCode == NoContent);
        Assert.Single(results, r => r.StatusCode == Conflict);
        var updated = (await op.GetFromJsonAsync<IncidentDetails>(path))!;
        Assert.Equal("TRIAGED", updated.Report.Status);
        Assert.Equal("High", updated.Report.Priority);
        Assert.Equal("Mechanical", updated.Category);
        Assert.NotNull(updated.SlaTarget);
        Assert.Equal(2, updated.History.Length);
        Assert.Equal("Supervisor", updated.History[0].Actor);
        Assert.Equal(input.Notes, updated.History[0].Reason);
        Assert.Equal(TimeSpan.Zero, updated.History[0].At.Offset);
        foreach (var target in new[] { "LINKED_TO_WORK_ORDER", "RESOLVED", "CLOSED", "REPORTED" })
            Assert.Equal(BadRequest, (await supervisor.PostAsJsonAsync(path + "/disposition",
                new DispositionInput(updated.Version, target, "Forbidden"))).StatusCode);
        var reject = new DispositionInput(updated.Version, "REJECTED", "Test report");
        Assert.Equal(Forbidden, (await op.PostAsJsonAsync(path + "/disposition", reject)).StatusCode);
        Assert.Equal(BadRequest, (await supervisor.PostAsJsonAsync(path + "/disposition", reject with { Reason = " " })).StatusCode);
        Assert.Equal(NoContent, (await supervisor.PostAsJsonAsync(path + "/disposition", reject)).StatusCode);
        var rejected = (await op.GetFromJsonAsync<IncidentDetails>(path))!;
        Assert.Equal("REJECTED", rejected.Report.Status);
        Assert.Equal(Conflict, (await supervisor.PostAsJsonAsync(path + "/triage", Review(rejected.Version))).StatusCode);
        await using var scope = fixture.Host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FactoryMindDbContext>();
        var error = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"""DELETE FROM "IncidentHistory" WHERE "IncidentId" = {item.Report.Id}"""));
        Assert.Equal("P0001", error.SqlState);
    }

    [Fact]
    public async Task DuplicateMustReferenceADistinctOpenOriginalOnTheSameAsset()
    {
        using var op = await Client("Operator");
        using var supervisor = await Client("Supervisor");
        var asset = await Machine("inc-dup");
        var original = await Submit(op, asset);
        var other = await Submit(op, await Machine("inc-another"));
        var copy = await Submit(op, asset);
        async Task<System.Net.HttpStatusCode> Link(IncidentDetails source, string code) =>
            (await supervisor.PostAsJsonAsync($"{Incidents}/{source.Report.Id}/disposition",
                new DispositionInput(source.Version, "DUPLICATE", "Same leak", code))).StatusCode;
        Assert.Equal(Conflict, await Link(copy, copy.Report.Code));
        Assert.Equal(NotFound, await Link(copy, other.Report.Code));
        Assert.Equal(NotFound, await Link(copy, "INC-MISSING"));
        Assert.Equal(NoContent, await Link(copy, original.Report.Code));
        var linked = (await supervisor.GetFromJsonAsync<IncidentDetails>($"{Incidents}/{copy.Report.Id}"))!;
        Assert.Equal(original.Report.Code, linked.OriginalCode);
        Assert.Equal("DUPLICATE", linked.Report.Status);
        var third = await Submit(op, asset);
        Assert.Equal(Conflict, await Link(third, copy.Report.Code));
        var parent = (await supervisor.GetFromJsonAsync<IncidentDetails>($"{Incidents}/{original.Report.Id}"))!;
        Assert.Equal(Conflict, await Link(parent, third.Report.Code));
        Assert.Equal(Conflict, await Link(linked, third.Report.Code));
    }

    [Fact]
    public async Task InactiveLocationBlocksNewReportsAndPreservesOriginalLocation()
    {
        var (assets, input) = await SetupAsset("inc-line");
        using var manager = await Client("Manager");
        using var op = await Client("Operator");
        using var admin = await Client("Admin");
        var id = await Create(manager, assets, input);
        var item = await Submit(op, id);
        var line = $"{Sites}/{fixture.A}/areas/{input.AreaId}/production-lines/{input.LineId}";
        Assert.Equal(NoContent, (await admin.PutAsJsonAsync(line, new UnitInput("old", "Changed", false))).StatusCode);
        Assert.Equal(NotFound, (await op.PostAsJsonAsync(Incidents, ReportFor(id))).StatusCode);
        var detail = (await op.GetFromJsonAsync<IncidentDetails>($"{Incidents}/{item.Report.Id}"))!;
        Assert.Equal("Filling / Line 2", detail.Report.Location);
    }

    [Fact]
    public async Task ReciprocalDuplicatesCannotBothCommit()
    {
        using var op = await Client("Operator");
        using var supervisor = await Client("Supervisor");
        var asset = await Machine("inc-race");
        var first = await Submit(op, asset);
        var second = await Submit(op, asset);
        Task<HttpResponseMessage> Link(IncidentDetails source, IncidentDetails target) =>
            supervisor.PostAsJsonAsync($"{Incidents}/{source.Report.Id}/disposition",
                new DispositionInput(source.Version, "DUPLICATE", "Same issue", target.Report.Code));
        var responses = await Task.WhenAll(Link(first, second), Link(second, first));
        Assert.Single(responses, r => r.StatusCode == NoContent);
        Assert.Single(responses, r => r.StatusCode == Conflict);
    }

    [Fact]
    public async Task AnotherOperatorAtTheSameSiteCannotReadOrAppendPhotos()
    {
        using var owner = await Client("Locked");
        using var peer = await Client("Dual");
        var site = $"{Sites}/{fixture.B}/incidents";
        var item = await Submit(owner, await Machine("inc-private", true), site);
        var path = $"{site}/{item.Report.Id}/photos";
        var png = Picture(SKEncodedImageFormat.Png);
        var response = await owner.PostAsync(path, Photo(png));
        var photo = (await response.Content.ReadFromJsonAsync<Created>())!.Id;
        Assert.Equal(NotFound, (await peer.GetAsync($"{path}/{photo}")).StatusCode);
        Assert.Equal(NotFound, (await peer.PostAsync(path, Photo(png))).StatusCode);
    }

    private static byte[] Picture(SKEncodedImageFormat format, int width = 8)
    {
        using var image = new SKBitmap(width, 8);
        image.Erase(SKColors.Orange);
        using var data = image.Encode(format, 85);
        return data.ToArray();
    }

    private static ByteArrayContent Photo(byte[] bytes, string type = "image/png")
    {
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue(type);
        return content;
    }

    [Fact]
    public async Task PhotoValidationRejectsSpoofsTraversalAndOversizeBodies()
    {
        using var op = await Client("Operator");
        var report = await Submit(op, await Machine("inc-badphoto"));
        var path = $"{Incidents}/{report.Report.Id}/photos";
        var png = Picture(SKEncodedImageFormat.Png);
        var named = Photo(png);
        named.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileName = "../private.png" };
        foreach (var invalid in new[] { named, Photo([]), Photo(png, "image/jpeg"), Photo(png, "image/svg+xml"),
            Photo(Picture(SKEncodedImageFormat.Png, 8193)),
            Photo("<svg/>"u8.ToArray()), Photo(png[..20].Concat(png[^12..]).ToArray()),
            Photo([0xff, 0xd8, 0xff, 1, 2, 0xff, 0xd9], "image/jpeg"), Photo(new byte[5 * 1024 * 1024 + 1]) })
            Assert.Equal(BadRequest, (await op.PostAsync(path, invalid)).StatusCode);
        Assert.Equal(BadRequest, (await op.PostAsync(path + "?name=..%2Fexample", Photo(png))).StatusCode);
        Assert.Equal(NotFound, (await op.GetAsync(path + "/..%2Fprivate.png")).StatusCode);
        Assert.Empty((await op.GetFromJsonAsync<IncidentDetails>($"{Incidents}/{report.Report.Id}"))!.Photos);
    }

    [Fact]
    public async Task PhotoDownloadsRequireExactIncidentAndCurrentAccess()
    {
        using var owner = await Client("Operator");
        using var supervisor = await Client("Supervisor");
        using var outside = await Client("Locked");
        using var anonymous = fixture.Host.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        var asset = await Machine("inc-photo");
        var item = await Submit(owner, asset);
        var other = await Submit(owner, asset);
        var path = $"{Incidents}/{item.Report.Id}";
        var png = Picture(SKEncodedImageFormat.Png);
        Assert.Equal(Forbidden, (await supervisor.PostAsync(path + "/photos", Photo(png))).StatusCode);
        var upload = await owner.PostAsync(path + "/photos", Photo(png));
        Assert.Equal(System.Net.HttpStatusCode.Created, upload.StatusCode);
        var photo = (await upload.Content.ReadFromJsonAsync<Created>())!.Id;
        var url = $"{path}/photos/{photo}";
        Assert.Equal(Unauthorized, (await anonymous.GetAsync(url)).StatusCode);
        Assert.Equal(NotFound, (await outside.GetAsync(url)).StatusCode);
        Assert.Equal(NotFound, (await owner.GetAsync($"{Incidents}/{other.Report.Id}/photos/{photo}")).StatusCode);
        Assert.Equal(OK, (await owner.GetAsync(url)).StatusCode);
        var response = await supervisor.GetAsync(url);
        Assert.Equal("image/jpeg", response.Content.Headers.ContentType!.MediaType);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition!.DispositionType);
        Assert.True(response.Headers.CacheControl!.NoStore);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        using var decoded = SKBitmap.Decode(await response.Content.ReadAsByteArrayAsync());
        Assert.Equal(8, decoded.Width);
        for (var i = 1; i < 5; i++)
            Assert.Equal(System.Net.HttpStatusCode.Created, (await owner.PostAsync(path + "/photos",
                Photo(Picture(SKEncodedImageFormat.Jpeg), "image/jpeg"))).StatusCode);
        Assert.Equal(Conflict, (await owner.PostAsync(path + "/photos", Photo(png))).StatusCode);
        var current = (await supervisor.GetFromJsonAsync<IncidentDetails>(path))!;
        Assert.Equal(5, current.Photos.Length);
        Assert.Equal(6, current.History.Length);
        Assert.Equal(NoContent, (await supervisor.PostAsJsonAsync(path + "/triage", Review(current.Version))).StatusCode);
        Assert.Equal(Conflict, (await owner.PostAsync(path + "/photos", Photo(png))).StatusCode);
    }
}
