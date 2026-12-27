using System.ComponentModel.DataAnnotations;
using FactoryMind.Application.Assets.Contracts;
using FactoryMind.Application.Copilot;
using FactoryMind.Application.Identity;
using FactoryMind.Application.Knowledge.Contracts;
using FactoryMind.Infrastructure.Knowledge;
using FactoryMind.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FactoryMind.Infrastructure.Copilot;

internal sealed class Chat(FactoryMindDbContext db, IAccounts accounts, IAssets assets, IIngestion ingestion,
    IEmbeddingClient embeddings, ILLMClient client) : IChat
{
    private async Task<IQueryable<ChatSession>> Owned(LibraryScope scope)
    {
        if ((await accounts.FactoriesAsync(scope.Actor, scope.Factory)).Length == 0)
            throw new KeyNotFoundException();
        return db.Set<ChatSession>().AsNoTracking()
            .Where(s => s.FactoryId == scope.Factory && s.OwnerId == scope.Actor &&
                s.Asset.Line.Active && s.Asset.Line.Area.Active && s.Asset.Line.Area.FactoryId == scope.Factory);
    }

    private async Task<ChatSession> Require(LibraryScope scope, Guid id, CancellationToken token)
    {
        var session = await (await Owned(scope)).SingleOrDefaultAsync(s => s.Id == id, token)
            ?? throw new KeyNotFoundException();
        await assets.Get(new(scope.Actor, scope.Factory), session.AssetId);
        return session;
    }

    public async Task<ChatIndex> List(LibraryScope scope, CancellationToken token) =>
        new(client.Mode, await (await Owned(scope)).OrderByDescending(s => s.Created)
            .Select(s => new SessionInfo(s.Id, s.AssetId, s.Asset.Code, s.Created)).ToArrayAsync(token));

    public async Task<SessionInfo> Start(LibraryScope scope, StartChat input, CancellationToken token)
    {
        var asset = await assets.Get(new(scope.Actor, scope.Factory), input.AssetId);
        var session = new ChatSession { OwnerId = scope.Actor, FactoryId = scope.Factory, AssetId = asset.Id };
        db.Record(scope.Actor, scope.Factory, "Chat", session.Id, "CREATE");
        db.Add(session);
        await db.SaveChangesAsync(token);
        return new(session.Id, asset.Id, asset.Code, session.Created);
    }

    private record LiveSource(Guid MessageId, Guid VersionId, int Ordinal, string Title, int Number, int Page, string Text);

    // Recheck immutable source IDs against current eligibility, including the grant, even on old conversations.
    private IQueryable<LiveSource> Live(LibraryScope scope, Guid session) => db.Database.SqlQuery<LiveSource>($"""
        SELECT m."Id" AS "MessageId", c."VersionId", c."Ordinal", v."Title", v."Number", c."Page", c."Text"
        FROM "ChatSession" s
        JOIN "ChatMessage" m ON m."SessionId"=s."Id" AND m."Pipeline"={embeddings.Profile.Key}
        JOIN "ChatSource" r ON r."MessageId"=m."Id"
        JOIN "DocumentChunk" c ON c."VersionId"=r."VersionId" AND c."Ordinal"=r."Ordinal"
        JOIN "DocumentVersion" v ON v."Id"=c."VersionId" AND v."FactoryId"=s."FactoryId" AND v."State"='Approved'
        JOIN ingestion j ON j.version_id=v."Id" AND j.pipeline=m."Pipeline" AND j.state='READY'
        JOIN chunk_embedding e ON e.version_id=j.version_id AND e.pipeline=j.pipeline AND e.ordinal=c."Ordinal"
        JOIN "Asset" a ON a."Id"=s."AssetId" AND a."FactoryId"=s."FactoryId"
        JOIN "Factory" f ON f."Id"=s."FactoryId" AND f."Active"
        JOIN "Company" co ON co."Id"=f."CompanyId" AND co."Active"
        WHERE s."Id"={session} AND s."FactoryId"={scope.Factory} AND s."OwnerId"={scope.Actor}
          AND EXISTS (SELECT 1 FROM "FactoryGrant" g WHERE g."UserId"=s."OwnerId" AND g."FactoryId"=s."FactoryId")
          AND (NOT EXISTS (SELECT 1 FROM "DocumentModel" d WHERE d."VersionId"=v."Id")
            OR EXISTS (SELECT 1 FROM "DocumentModel" d WHERE d."VersionId"=v."Id" AND d."ModelId"=a."ModelId"))
        """);

    private async Task<Message[]> Render(LibraryScope scope, Guid session, Guid? single, CancellationToken token)
    {
        await Require(scope, session, token);
        var rows = await db.Set<ChatMessage>().AsNoTracking()
            .Where(m => m.SessionId == session && (single == null || m.Id == single))
            .OrderByDescending(m => m.At).ThenByDescending(m => m.Id).Take(50)
            .Select(m => new { m.Id, m.Question, m.At, m.Mode, Count = m.Sources.Count }).ToArrayAsync(token);
        var ids = rows.Select(m => m.Id).ToArray();
        var sources = await Live(scope, session).Where(s => ids.Contains(s.MessageId))
            .OrderBy(s => s.VersionId).ThenBy(s => s.Ordinal).ToArrayAsync(token);
        return rows.Reverse().Select(m =>
        {
            var citations = sources.Where(s => s.MessageId == m.Id).Select(s =>
                new Citation($"{s.VersionId:D}/{s.Ordinal}", s.VersionId, s.Title, s.Number, s.Page, s.Text)).ToArray();
            var state = m.Count == 0 ? "Abstained" : citations.Length == m.Count ? "Grounded" : "Unavailable";
            return new Message(m.Id, m.Question, m.At, m.Mode, state, state == "Grounded" ? citations : []);
        }).ToArray();
    }

    public Task<Message[]> History(LibraryScope scope, Guid session, CancellationToken token) =>
        Render(scope, session, null, token);

    public async Task<Message> Ask(LibraryScope scope, Guid session, AskChat input, CancellationToken token)
    {
        var chat = await Require(scope, session, token);
        if (string.IsNullOrWhiteSpace(input.Question) || input.Question.Length > 1000 || input.Question.Contains('\0'))
            throw new ValidationException();
        var question = input.Question.Trim();
        var matches = await ingestion.Search(scope, new(chat.AssetId, question, 12), token);
        var selected = await Grounding.SelectAsync(client, question, matches, token);
        await using var tx = await db.Database.BeginTransactionAsync(token);
        var message = new ChatMessage
        {
            SessionId = session, Question = question, Mode = client.Mode, Pipeline = embeddings.Profile.Key,
            PromptVersion = PromptVersions.Evidence
        };
        foreach (var match in selected) message.Sources.Add(new(message.Id, match.VersionId, match.Ordinal));
        db.Record(scope.Actor, scope.Factory, "Chat", session, "ASK");
        db.Add(message);
        await db.SaveChangesAsync(token);
        var response = (await Render(scope, session, message.Id, token)).Single();
        await tx.CommitAsync(token);
        return response;
    }

    public async Task<CitedFile> Open(LibraryScope scope, Guid session, Guid message, Guid version, int ordinal,
        CancellationToken token)
    {
        await Require(scope, session, token);
        return await Live(scope, session).Where(s => s.MessageId == message && s.VersionId == version && s.Ordinal == ordinal)
            .Join(db.Set<DocumentFile>(), s => s.VersionId, f => f.VersionId, (s, f) => new CitedFile(f.Bytes, s.Page))
            .SingleOrDefaultAsync(token) ?? throw new KeyNotFoundException();
    }
}
