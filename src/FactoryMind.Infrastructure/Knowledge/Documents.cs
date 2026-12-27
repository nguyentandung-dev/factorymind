using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using FactoryMind.Application.Administration;
using FactoryMind.Application.Assets.Contracts;
using FactoryMind.Application.Identity;
using FactoryMind.Application.Knowledge.Contracts;
using FactoryMind.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FactoryMind.Infrastructure.Knowledge;

internal sealed class Documents(FactoryMindDbContext db, IAccounts accounts, IAssets assets, IPdfParser parser, IIngestion ingestion) : IDocuments
{
    private async Task<bool> Editor(LibraryScope scope, bool managerOnly = false)
    {
        if ((await accounts.FactoriesAsync(scope.Actor, scope.Factory, "Manager")).Length > 0) return true;
        if (!managerOnly && (await accounts.FactoriesAsync(scope.Actor, scope.Factory, "Supervisor")).Length > 0) return true;
        if ((await accounts.FactoriesAsync(scope.Actor, scope.Factory)).Length == 0) throw new KeyNotFoundException();
        return false;
    }

    private IQueryable<DocumentVersion> Versions(LibraryScope scope) =>
        db.Set<DocumentVersion>().Where(v => v.FactoryId == scope.Factory);

    private async Task<IQueryable<DocumentVersion>> Visible(LibraryScope scope, bool approvedOnly = false)
    {
        var editor = await Editor(scope);
        return editor && !approvedOnly ? Versions(scope) : Versions(scope).Where(v => v.State == "Approved");
    }

    public async Task<Revision[]> List(LibraryScope scope) =>
        await (await Visible(scope)).OrderBy(v => v.Title).ThenByDescending(v => v.Number)
            .Select(v => new Revision(v.Id, v.DocumentId, v.Number, v.Title,
                v.Models.Select(m => m.ModelId).Order().ToArray(), v.State, v.Pages, v.Chunks.Count, v.Sha256,
                v.History.OrderBy(h => h.At).Select(h => new DocumentEvent(h.Actor, h.At, h.Action)).ToArray()))
            .AsSplitQuery().ToArrayAsync();

    public async Task<Guid> Upload(LibraryScope scope, Guid? documentId, string title, Guid[] models,
        Stream source, CancellationToken token)
    {
        if (!await Editor(scope)) throw new AccessDeniedException();
        if (string.IsNullOrWhiteSpace(title) || title.Length > 160 || title.Any(char.IsControl) ||
            models.Length > 100 || models.Distinct().Count() != models.Length) throw new ValidationException();
        var catalog = await assets.Catalog(new(scope.Actor, scope.Factory));
        if (models.Any(id => !catalog.Any(m => m.Id == id && m.Active && m.Kind == "models")))
            throw new ValidationException();
        var number = 1;
        if (documentId.HasValue)
        {
            var latest = await Versions(scope).Where(v => v.DocumentId == documentId)
                .OrderByDescending(v => v.Number).FirstOrDefaultAsync(token) ?? throw new KeyNotFoundException();
            if (latest.State is "Pending" or "Reviewed") throw new ConflictException();
            number = latest.Number + 1;
        }

        using var buffer = new MemoryStream();
        var block = new byte[65536];
        int size;
        while ((size = await source.ReadAsync(block, token)) > 0)
        {
            if (buffer.Length + size > 10 * 1024 * 1024) throw new ValidationException();
            buffer.Write(block, 0, size);
        }
        var bytes = buffer.ToArray();
        var pages = await parser.Parse(bytes, token);
        var version = new DocumentVersion
        {
            FactoryId = scope.Factory, DocumentId = documentId ?? Guid.NewGuid(), Number = number,
            Title = title.Trim(), Sha256 = Convert.ToHexString(SHA256.HashData(bytes)), Pages = pages.Length
        };
        foreach (var model in models) version.Models.Add(new(scope.Factory, version.Id, model));
        for (var i = 0; i < pages.Length; i++)
        {
            var page = pages[i];
            if (string.IsNullOrWhiteSpace(page)) continue;
            for (var start = 0; start < page.Length;)
            {
                var end = Math.Min(start + 1000, page.Length);
                if (char.IsHighSurrogate(page[end - 1])) end--;
                version.Chunks.Add(new(version.Id, i + 1, version.Chunks.Count, page[start..end]));
                start = end;
            }
        }
        if (version.Chunks.Count == 0) throw new UnsupportedScanException();
        version.History.Add(new(version.Id, scope.Actor, DateTimeOffset.UtcNow, "Uploaded"));
        db.Record(scope.Actor, scope.Factory, "Document", version.Id, "Uploaded");
        db.Add(version);
        db.Add(new DocumentFile(version.Id, bytes));
        await db.SaveChangesAsync(token);
        return version.Id;
    }

    public async Task Change(LibraryScope scope, Guid version, string action)
    {
        if (!await Editor(scope, action != "review")) throw new AccessDeniedException();
        await using var tx = await db.Database.BeginTransactionAsync();
        var item = await Versions(scope).SingleOrDefaultAsync(v => v.Id == version) ?? throw new KeyNotFoundException();
        void Transition(DocumentVersion row, string state)
        {
            db.Record(scope.Actor, scope.Factory, "Document", row.Id, state);
            row.State = state;
            row.History.Add(new(row.Id, scope.Actor, DateTimeOffset.UtcNow, state));
        }
        try
        {
            switch (action, item.State)
            {
                case ("review", "Pending"):
                    Transition(item, "Reviewed");
                    break;
                case ("approve", "Reviewed"):
                    var current = await Versions(scope).SingleOrDefaultAsync(v =>
                        v.DocumentId == item.DocumentId && v.State == "Approved");
                    if (current != null)
                    {
                        Transition(current, "Superseded");
                        await db.SaveChangesAsync();
                    }
                    Transition(item, "Approved");
                    break;
                case ("retire", "Approved" or "Pending" or "Reviewed"):
                    Transition(item, "Retired");
                    break;
                default: throw new ConflictException();
            }
            await db.SaveChangesAsync();
            if (item.State == "Approved") await ingestion.Enqueue(item.Id);
            await tx.CommitAsync();
        }
        catch (DbUpdateConcurrencyException) { throw new ConflictException(); }
    }

    public async Task<byte[]> Download(LibraryScope scope, Guid version) =>
        await (await Visible(scope)).Where(v => v.Id == version)
            .Join(db.Set<DocumentFile>(), v => v.Id, f => f.VersionId, (_, f) => f.Bytes)
            .SingleOrDefaultAsync() ?? throw new KeyNotFoundException();

    public async Task<Passage[]> Read(LibraryScope scope, Guid version, bool approvedOnly)
    {
        var passages = await (await Visible(scope, approvedOnly)).Where(v => v.Id == version)
            .SelectMany(v => v.Chunks).OrderBy(c => c.Ordinal)
            .Select(c => new Passage(c.VersionId, c.Page, c.Ordinal, c.Text)).ToArrayAsync();
        return passages.Length > 0 ? passages : throw new KeyNotFoundException();
    }
}
