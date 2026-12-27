using System.Net.Http.Json;
using FactoryMind.Application.Knowledge.Contracts;
using FactoryMind.Infrastructure;
using FactoryMind.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static System.Net.HttpStatusCode;

namespace FactoryMind.IntegrationTests;

public partial class AdministrationTests
{
    private async Task<Guid> PublishPdf(HttpClient manager, Guid model, string[] pages, Guid? document = null)
    {
        var response = await UploadPdf(manager, Pdf(pages), "&models=" + model +
            (document == null ? "" : "&documentId=" + document));
        response.EnsureSuccessStatusCode();
        var id = (await response.Content.ReadFromJsonAsync<Created>())!.Id;
        foreach (var action in new[] { "review", "approve" })
            Assert.Equal(NoContent, (await manager.PostAsync($"{Library}/{id}/{action}", null)).StatusCode);
        return id;
    }

    private static async Task<bool> Ingest(IServiceProvider services, CancellationToken token = default)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IIngestion>().RunNext(token);
    }

    private async Task<IngestionStatus> Job(HttpClient manager, Guid id) =>
        (await manager.GetFromJsonAsync<IngestionStatus[]>(Library + "/ingestion"))!.Single(j => j.VersionId == id);

    [Fact]
    public async Task VectorSearchRanksEligibleChunksAndInvalidatesOldVersions()
    {
        using var manager = await Client("Manager");
        using var tech = await Client("Technician");
        using var other = await Client("Other");
        var (path, input) = await SetupAsset("vector-a");
        var asset = await Create(manager, path, input);
        var (_, wrong) = await SetupAsset("vector-b");
        var foreign = await Machine("vector-c", true);
        var id = await PublishPdf(manager, input.ModelId, ["drive", "", "drive belt", "thermal"]);
        var incompatible = await PublishPdf(manager, wrong.ModelId, ["drive belt"]);
        var query = new SimilarityQuery(asset, "drive belt", 2);
        async Task<Match[]> Find()
        {
            var result = await tech.PostAsJsonAsync(Library + "/search", query);
            result.EnsureSuccessStatusCode();
            return (await result.Content.ReadFromJsonAsync<Match[]>())!;
        }
        Assert.Empty(await Find());
        Assert.Equal(NotFound, (await other.PostAsJsonAsync(Library + "/search", query)).StatusCode);
        Assert.Equal(NotFound, (await tech.PostAsJsonAsync(Library + "/search", query with { AssetId = foreign })).StatusCode);
        Assert.Equal(BadRequest, (await tech.PostAsJsonAsync(Library + "/search", query with { TopK = 0 })).StatusCode);
        while (await Ingest(fixture.Host.Services)) { }
        var matches = await Find();
        Assert.Equal(new[] { 3, 1 }, matches.Select(m => m.Page));
        Assert.Equal($"{id}/1", matches[0].ChunkId);
        Assert.Equal("drive belt", matches[0].Text);
        Assert.All(matches, m => Assert.Equal(id, m.VersionId));
        var row = (await manager.GetFromJsonAsync<Revision[]>(Library))!.Single(r => r.Id == id);
        var replacement = await PublishPdf(manager, input.ModelId, ["replacement"], row.DocumentId);
        Assert.Empty(await Find());
        Assert.True(await Ingest(fixture.Host.Services));
        Assert.Equal(replacement, Assert.Single(await Find()).VersionId);
        Assert.Equal(NoContent, (await manager.PostAsync($"{Library}/{replacement}/retire", null)).StatusCode);
        Assert.Empty(await Find());
        Assert.Equal(NoContent, (await manager.PostAsync($"{Library}/{incompatible}/retire", null)).StatusCode);
    }

    private sealed class PausedClient(IEmbeddingClient inner) : IEmbeddingClient
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Resume { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public EmbeddingProfile Profile => inner.Profile;
        public async ValueTask<float[]> Embed(string text, CancellationToken token)
        {
            Started.TrySetResult();
            await Resume.Task.WaitAsync(token);
            return await inner.Embed(text, token);
        }
    }

    [Fact]
    public async Task IngestionRejectsExpiredOwnerAndSeparatesPipelines()
    {
        using var manager = await Client("Manager");
        var services = fixture.Host.Services;
        while (await Ingest(services)) { }
        var (path, input) = await SetupAsset("lease");
        var asset = await Create(manager, path, input);
        var id = await PublishPdf(manager, input.ModelId, ["valve"]);
        var paused = new PausedClient(services.GetRequiredService<IEmbeddingClient>());
        await using var first = Processor(paused);
        var stale = Ingest(first);
        await paused.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(await Ingest(services));
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FactoryMindDbContext>();
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE ingestion SET available_at=now() WHERE version_id={id}");
        Assert.True(await Ingest(services));
        paused.Resume.SetResult();
        await Assert.ThrowsAsync<InvalidDataException>(() => stale);
        Assert.Equal(new IngestionStatus(id, "READY", 2), await Job(manager, id));

        var config = new ConfigurationBuilder().AddConfiguration(services.GetRequiredService<IConfiguration>())
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Embedding:Model"] = "fixture", ["Embedding:Version"] = "2", ["Embedding:Dimensions"] = "64"
            }).Build();
        await using var alternate = new ServiceCollection().AddLogging().AddSingleton<IConfiguration>(config)
            .AddInfrastructure(config).BuildServiceProvider(validateScopes: true);
        Assert.Equal(new EmbeddingProfile("fixture", "2", 64), alternate.GetRequiredService<IEmbeddingClient>().Profile);
        await using var alternateScope = alternate.CreateAsyncScope();
        var jobs = alternateScope.ServiceProvider.GetRequiredService<IIngestion>();
        var actor = (await db.Users.SingleAsync(u => u.UserName == "Manager")).Id;
        var site = new LibraryScope(actor, fixture.A);
        Assert.Empty(await jobs.Search(site, new(asset, "valve"), default));
        while (await Ingest(alternate)) { }
        Assert.Equal(id, Assert.Single(await jobs.Search(site, new(asset, "valve"), default)).VersionId);
        Assert.Equal(2, await db.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM chunk_embedding WHERE version_id={id}
            """).SingleAsync());
        Assert.Equal(NoContent, (await manager.PostAsync($"{Library}/{id}/retire", null)).StatusCode);
        Assert.Empty(await jobs.Search(site, new(asset, "valve"), default));
    }

    private sealed class BrokenClient(IEmbeddingClient offline, CancellationTokenSource? stop = null) : IEmbeddingClient
    {
        public EmbeddingProfile Profile => offline.Profile;
        public ValueTask<float[]> Embed(string text, CancellationToken token)
        {
            if (text == "second")
            {
                stop?.Cancel();
                token.ThrowIfCancellationRequested();
                return ValueTask.FromResult(new[] { float.NaN });
            }
            return offline.Embed(text, token);
        }
    }

    private ServiceProvider Processor(IEmbeddingClient client) => new ServiceCollection()
        .AddInfrastructure(fixture.Host.Services.GetRequiredService<IConfiguration>())
        .AddSingleton(client).BuildServiceProvider(validateScopes: true);

    [Fact]
    public async Task IngestionFencesConcurrentWorkersRecoversAndRequiresManagerForRetry()
    {
        using var manager = await Client("Manager");
        using var tech = await Client("Technician");
        using var other = await Client("Other");
        var services = fixture.Host.Services;
        while (await Ingest(services)) { }
        var (_, input) = await SetupAsset("ingestion");
        var id = await PublishPdf(manager, input.ModelId, ["first", "second"]);
        var retry = $"{Library}/{id}/retry";
        var offline = services.GetRequiredService<IEmbeddingClient>();
        using var cancellation = new CancellationTokenSource();
        await using var interrupted = Processor(new BrokenClient(offline, cancellation));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Ingest(interrupted, cancellation.Token));
        Assert.Equal(new IngestionStatus(id, "PENDING", 0), await Job(manager, id));

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FactoryMindDbContext>();
        await using var broken = Processor(new BrokenClient(offline));
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            await Assert.ThrowsAsync<InvalidDataException>(() => Ingest(broken));
            Assert.Equal(new IngestionStatus(id, attempt == 3 ? "FAILED" : "PENDING", attempt), await Job(manager, id));
            Assert.False(await Ingest(broken));
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE ingestion SET available_at=now() WHERE version_id={id}");
        }
        Task<int> Count() => db.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM chunk_embedding WHERE version_id={id}
            """).SingleAsync();
        Assert.Equal(0, await Count());
        Assert.Equal(Forbidden, (await tech.PostAsync(retry, null)).StatusCode);
        Assert.Equal(NotFound, (await other.PostAsync(retry, null)).StatusCode);
        Assert.Equal(NoContent, (await manager.PostAsync(retry, null)).StatusCode);
        Assert.Equal(Conflict, (await manager.PostAsync(retry, null)).StatusCode);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE ingestion SET state='PROCESSING', attempts=1, lease={Guid.NewGuid()},
                available_at=now()-interval '1 second' WHERE version_id={id}
            """);
        Assert.Equal("PROCESSING", (await Job(manager, id)).State);
        await using var restarted = Processor(offline);
        var runs = await Task.WhenAll(Ingest(restarted), Ingest(services), Ingest(services));
        Assert.Single(runs, b => b);
        Assert.Equal(new IngestionStatus(id, "READY", 2), await Job(manager, id));
        Assert.False(await Ingest(restarted));
        Assert.Equal(2, await Count());
        Assert.Equal(NoContent, (await manager.PostAsync($"{Library}/{id}/retire", null)).StatusCode);
    }
}
