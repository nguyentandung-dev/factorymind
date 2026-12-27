using System.ComponentModel.DataAnnotations;
using System.Globalization;
using FactoryMind.Application.Administration;
using FactoryMind.Application.Assets.Contracts;
using FactoryMind.Application.Identity;
using FactoryMind.Application.Knowledge.Contracts;
using FactoryMind.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FactoryMind.Infrastructure.Knowledge;

internal sealed class Ingestion(FactoryMindDbContext db, IEmbeddingClient client, IAccounts accounts,
    IAssets assets) : IIngestion
{
    private string Pipeline => client.Profile.Key;

    public Task Enqueue(Guid version) => db.Database.ExecuteSqlInterpolatedAsync($"""
        INSERT INTO ingestion(version_id, pipeline)
        SELECT "Id", {Pipeline} FROM "DocumentVersion" WHERE "Id" = {version} AND "State" = 'Approved'
        ON CONFLICT DO NOTHING
        """);

    private async Task Authorize(LibraryScope scope)
    {
        if ((await accounts.FactoriesAsync(scope.Actor, scope.Factory)).Length == 0) throw new KeyNotFoundException();
    }

    public async Task<IngestionStatus[]> Status(LibraryScope scope, CancellationToken token)
    {
        await Authorize(scope);
        return await db.Database.SqlQuery<IngestionStatus>($"""
            SELECT v."Id" AS "VersionId", coalesce(j.state,'PENDING') AS "State", coalesce(j.attempts,0) AS "Attempts"
            FROM "DocumentVersion" v LEFT JOIN ingestion j ON j.version_id=v."Id" AND j.pipeline={Pipeline}
            WHERE v."FactoryId"={scope.Factory} AND v."State"='Approved'
            """).ToArrayAsync(token);
    }

    public async Task Retry(LibraryScope scope, Guid version, CancellationToken token)
    {
        await Authorize(scope);
        if ((await accounts.FactoriesAsync(scope.Actor, scope.Factory, "Manager")).Length == 0)
            throw new AccessDeniedException();
        if (!await db.Set<DocumentVersion>().AnyAsync(v => v.Id == version && v.FactoryId == scope.Factory, token))
            throw new KeyNotFoundException();
        await using var tx = await db.Database.BeginTransactionAsync(token);
        var changed = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE ingestion j SET state='PENDING', attempts=0, available_at=now()
            FROM "DocumentVersion" v WHERE j.version_id=v."Id" AND v."Id"={version}
              AND v."FactoryId"={scope.Factory} AND v."State"='Approved' AND j.pipeline={Pipeline} AND j.state='FAILED'
            """, token);
        if (changed != 1) throw new ConflictException();
        db.Record(scope.Actor, scope.Factory, "Ingestion", version, "RETRY");
        await db.SaveChangesAsync(token);
        await tx.CommitAsync(token);
    }

    private async Task<string> Vector(string text, CancellationToken token)
    {
        var values = await client.Embed(text, token);
        if (values.Length != client.Profile.Dimensions || !values.All(float.IsFinite) || !values.Any(v => v != 0))
            throw new InvalidDataException();
        return "[" + string.Join(',', values.Select(x => x.ToString("R", CultureInfo.InvariantCulture))) + "]";
    }

    public async Task<Match[]> Search(LibraryScope scope, SimilarityQuery input, CancellationToken token)
    {
        await Authorize(scope);
        if (input.TopK is < 1 or > 50 || string.IsNullOrWhiteSpace(input.Text) || input.Text.Length > 2000)
            throw new ValidationException();
        var asset = await assets.Get(new(scope.Actor, scope.Factory), input.AssetId);
        var query = await Vector(input.Text, token);
        // Filter first. Exact ranking avoids under-filled results from approximate global top-k filtering.
        return await db.Database.SqlQuery<Match>($"""
            WITH eligible AS MATERIALIZED (
                SELECT e.version_id, e.ordinal, e.embedding
                FROM "DocumentVersion" v
                JOIN ingestion j ON j.version_id=v."Id" AND j.pipeline={Pipeline} AND j.state='READY'
                JOIN chunk_embedding e USING (version_id, pipeline)
                JOIN "Asset" a ON a."FactoryId"=v."FactoryId" AND a."Id"={asset.Id} AND a."ModelId"={asset.ModelId}
                JOIN "Factory" f ON f."Id"=v."FactoryId" AND f."Active"
                JOIN "Company" co ON co."Id"=f."CompanyId" AND co."Active"
                WHERE v."FactoryId"={scope.Factory} AND v."State"='Approved'
                  AND EXISTS (SELECT 1 FROM "FactoryGrant" g WHERE g."UserId"={scope.Actor} AND g."FactoryId"=v."FactoryId")
                  AND (NOT EXISTS (SELECT 1 FROM "DocumentModel" m WHERE m."VersionId"=v."Id")
                    OR EXISTS (SELECT 1 FROM "DocumentModel" m WHERE m."VersionId"=v."Id" AND m."ModelId"=a."ModelId"))
            )
            SELECT c."VersionId", c."Ordinal", c."Page", c."Text", e.embedding <=> {query}::vector AS "Distance"
            FROM eligible e JOIN "DocumentChunk" c ON c."VersionId"=e.version_id AND c."Ordinal"=e.ordinal
            ORDER BY "Distance", c."VersionId", c."Ordinal" LIMIT {input.TopK}
            """).ToArrayAsync(token);
    }

    private async Task<Guid?> Claim(Guid lease, CancellationToken token)
    {
        // Also cover approvals from before this migration or from a previous embedding profile.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO ingestion(version_id, pipeline)
            SELECT v."Id", {Pipeline} FROM "DocumentVersion" v WHERE v."State"='Approved'
              AND NOT EXISTS (SELECT 1 FROM ingestion j WHERE j.version_id=v."Id" AND j.pipeline={Pipeline})
            ORDER BY v."Id" LIMIT 64 ON CONFLICT DO NOTHING
            """, token);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE ingestion SET state='FAILED', lease=NULL
            WHERE pipeline={Pipeline} AND state='PROCESSING' AND available_at <= now() AND attempts=3
            """, token);
        var claimed = await db.Database.SqlQuery<Guid>($"""
            WITH candidate AS (
                SELECT j.version_id FROM ingestion j JOIN "DocumentVersion" v ON v."Id"=j.version_id
                WHERE v."State"='Approved' AND j.pipeline={Pipeline} AND j.state IN ('PENDING','PROCESSING')
                  AND j.attempts < 3 AND j.available_at <= now()
                ORDER BY j.available_at, j.version_id LIMIT 1 FOR UPDATE OF j SKIP LOCKED
            )
            UPDATE ingestion j SET state='PROCESSING', attempts=attempts+1, lease={lease},
                available_at=now()+interval '2 minutes'
            FROM candidate c WHERE j.version_id=c.version_id AND j.pipeline={Pipeline}
            RETURNING j.version_id AS "Value"
            """).ToArrayAsync(token);
        return claimed.Length == 0 ? null : claimed[0];
    }

    public async Task<bool> RunNext(CancellationToken token)
    {
        var lease = Guid.NewGuid();
        var version = await Claim(lease, token);
        if (version == null) return false;
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromSeconds(90));
            await Process(version.Value, lease, deadline.Token);
        }
        catch (Exception)
        {
            // A cancelled host gives its attempt back. A lost connection leaves a recoverable lease.
            var cancelled = token.IsCancellationRequested;
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE ingestion SET state=CASE WHEN attempts=3 AND NOT {cancelled} THEN 'FAILED' ELSE 'PENDING' END,
                    attempts=attempts-CASE WHEN {cancelled} THEN 1 ELSE 0 END, lease=NULL,
                    available_at=now()+CASE WHEN {cancelled} THEN interval '0' ELSE attempts*interval '5 seconds' END
                WHERE version_id={version.Value} AND pipeline={Pipeline} AND lease={lease}
                """, CancellationToken.None);
            throw;
        }
        return true;
    }

    private async Task Process(Guid version, Guid lease, CancellationToken token)
    {
        var chunks = await db.Set<DocumentChunk>().AsNoTracking().Where(c => c.VersionId == version)
            .OrderBy(c => c.Ordinal).ToArrayAsync(token);
        if (chunks.Length == 0) throw new InvalidDataException();
        var vectors = new string[chunks.Length];
        for (var i = 0; i < chunks.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            if (chunks[i].Ordinal != i) throw new InvalidDataException();
            vectors[i] = await Vector(chunks[i].Text, token);
        }

        await using var tx = await db.Database.BeginTransactionAsync(token);
        var written = await db.Database.ExecuteSqlInterpolatedAsync($"""
            WITH owned AS (
                SELECT j.version_id FROM ingestion j JOIN "DocumentVersion" v ON v."Id"=j.version_id
                WHERE j.version_id={version} AND j.pipeline={Pipeline} AND j.lease={lease}
                  AND j.available_at > now() AND v."State"='Approved' FOR UPDATE OF j, v
            )
            INSERT INTO chunk_embedding(version_id, pipeline, ordinal, embedding)
            SELECT version_id, {Pipeline}, n-1, value::vector
            FROM owned CROSS JOIN unnest({vectors}::text[]) WITH ORDINALITY AS data(value,n)
            """, token);
        if (written != chunks.Length) throw new InvalidDataException();
        var ready = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE ingestion SET state='READY', lease=NULL
            WHERE version_id={version} AND pipeline={Pipeline} AND lease={lease}
              AND (SELECT count(*) FROM "DocumentChunk" WHERE "VersionId"={version})={written}
            """, token);
        if (ready != 1) throw new InvalidDataException();
        await tx.CommitAsync(token);
    }
}
