using System.ComponentModel.DataAnnotations;
using System.Globalization;
using FactoryMind.Application.Administration;
using FactoryMind.Application.Assets.Contracts;
using FactoryMind.Application.Incidents.Contracts;
using FactoryMind.Domain.Incidents;
using FactoryMind.Infrastructure.Identity;
using FactoryMind.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using static FactoryMind.Domain.Incidents.IncidentStatus;

namespace FactoryMind.Infrastructure.Incidents;

internal sealed class IncidentDirectory(FactoryMindDbContext db, IAssets assets) : IIncidents, IIncidentLinks
{
    private sealed record Access(bool Report, bool Supervise, string Username);

    private async Task<Access> Authorize(IncidentScope scope)
    {
        var grants = await (from grant in db.Set<FactoryGrant>()
                            join user in db.Users on grant.UserId equals user.Id
                            join role in db.Roles on grant.RoleId equals role.Id
                            join site in db.Set<Factory>() on grant.FactoryId equals site.Id
                            where user.Id == scope.Actor && site.Id == scope.Factory &&
                                site.Active && site.Company.Active
                            select new { role.Name, user.UserName }).ToArrayAsync();
        if (grants.Length == 0) throw new KeyNotFoundException();
        var access = new Access(grants.Any(g => g.Name == "Operator"), grants.Any(g => g.Name == "Supervisor"),
            grants[0].UserName!);
        if (!access.Report && !access.Supervise) throw new AccessDeniedException();
        return access;
    }

    private IQueryable<Incident> Visible(IncidentScope scope, Access access) =>
        db.Set<Incident>().Where(i => i.FactoryId == scope.Factory && (access.Supervise || i.ReporterId == scope.Actor));

    private async Task<Incident> Find(IncidentScope scope, Access access, Guid id) =>
        await Visible(scope, access).SingleOrDefaultAsync(i => i.Id == id) ?? throw new KeyNotFoundException();

    private static string Text(string value, int limit)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > limit || value.Contains('\0'))
            throw new ValidationException();
        return value.Trim();
    }

    private static DateTimeOffset Timestamp(string value)
    {
        var formats = new[] { "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'" };
        if (!DateTimeOffset.TryParseExact(value, formats, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var instant) || instant == default)
            throw new ValidationException();
        return instant;
    }

    private static IncidentSummary Summary(Incident i) => new(i.Id, i.Code, i.AssetId, i.AssetCode, i.AssetName,
        i.Location, i.Description, i.DetectedAt, i.ProductionStopped, i.ReporterId, i.Reporter,
        i.ReportedAt, i.Status.ToString(), i.Priority);

    public async Task<ReportedAsset[]> ReportedAssets(IncidentScope scope)
    {
        var visible = Visible(scope, await Authorize(scope));
        var assets = await visible.GroupBy(i => i.AssetId)
            .Select(g => g.OrderByDescending(i => i.ReportedAt).ThenBy(i => i.Id)
                .Select(i => new ReportedAsset(i.AssetId, i.AssetCode, i.AssetName)).First()).ToArrayAsync();
        return assets.OrderBy(a => a.Code).ThenBy(a => a.Id).ToArray();
    }

    public async Task<IncidentPage> List(IncidentScope scope, IncidentSearch search)
    {
        var (q, status, assetId, priority, from, to, asOf, page, size) = search;
        var cutoff = asOf?.ToUniversalTime() ?? DateTimeOffset.UtcNow;
        var query = Visible(scope, await Authorize(scope)).AsNoTracking().Where(i => i.ReportedAt <= cutoff);
        if (page is < 1 or > 1000000 || size is < 1 or > 100 || q?.Length > 160) throw new ValidationException();
        if (from > to || to == DateOnly.MaxValue) throw new ValidationException();
        if (from.HasValue)
        {
            var start = from.Value.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            query = query.Where(i => i.DetectedAt >= start);
        }
        if (to.HasValue)
        {
            var end = to.Value.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            query = query.Where(i => i.DetectedAt < end);
        }
        if (assetId.HasValue) query = query.Where(i => i.AssetId == assetId);
        if (priority != null)
        {
            if (priority is not ("Low" or "Medium" or "High" or "Critical" or "Unrated")) throw new ValidationException();
            query = priority == "Unrated" ? query.Where(i => i.Priority == null) : query.Where(i => i.Priority == priority);
        }
        if (status != null)
        {
            if (!Enum.TryParse<IncidentStatus>(status, out var state) || !Enum.IsDefined(state) || state.ToString() != status)
                throw new ValidationException();
            query = query.Where(i => i.Status == state);
        }
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = Text(q, 160).ToUpperInvariant();
            query = query.Where(i => i.Code.Contains(term) || i.AssetCode.Contains(term) ||
                i.AssetName.ToUpper().Contains(term) || i.Description.ToUpper().Contains(term) ||
                i.Location.ToUpper().Contains(term) || i.Reporter.ToUpper().Contains(term) ||
                db.Set<IncidentHistory>().Any(h => h.IncidentId == i.Id && h.WorkOrderCode != null &&
                    h.WorkOrderCode.Contains(term)));
        }
        var rows = await query.OrderByDescending(i => i.ReportedAt).ThenBy(i => i.Id)
            .Skip((page - 1) * size).Take(size).ToArrayAsync();
        return new(rows.Select(Summary).ToArray(), await query.CountAsync(), cutoff);
    }

    public async Task<IncidentDetails> Get(IncidentScope scope, Guid id)
    {
        var access = await Authorize(scope);
        var item = await Find(scope, access, id);
        var photos = await db.Set<IncidentPhoto>().Where(p => p.IncidentId == id).OrderBy(p => p.Id)
            .Select(p => p.Id).ToArrayAsync();
        var events = await db.Set<IncidentHistory>().Where(h => h.IncidentId == id).OrderByDescending(h => h.Id)
            .Select(h => new IncidentEvent(h.ActorId, h.Actor, h.At, h.Action, h.From, h.To, h.Reason,
                h.WorkOrderId, h.WorkOrderCode)).ToArrayAsync();
        var original = item.OriginalId == null ? null : await Visible(scope, access)
            .Where(i => i.Id == item.OriginalId).Select(i => i.Code).SingleOrDefaultAsync();
        return new(Summary(item), item.Version, item.Category, item.Notes, item.SlaTarget, original, photos, events);
    }

    public async Task<string> Link(IncidentScope scope, Guid id, Guid assetId, Guid orderId, string orderCode)
    {
        var access = await Authorize(scope);
        if (!access.Supervise) throw new AccessDeniedException();
        var item = await db.Set<Incident>().FromSqlInterpolated($"""
            SELECT * FROM "Incident" WHERE "Id" = {id} AND "FactoryId" = {scope.Factory}
                AND "AssetId" = {assetId} FOR UPDATE
            """).SingleOrDefaultAsync() ?? throw new KeyNotFoundException();
        if (item.Status is not (TRIAGED or LINKED_TO_WORK_ORDER)) throw new ConflictException();
        db.Record(scope.Actor, scope.Factory, "Incident", id, "LINK");
        db.Add(new IncidentHistory
        {
            IncidentId = id, ActorId = scope.Actor, Actor = access.Username, Action = "LINK",
            From = item.Status.ToString(), To = LINKED_TO_WORK_ORDER.ToString(),
            Reason = "Corrective work order created", WorkOrderId = orderId, WorkOrderCode = orderCode
        });
        item.Status = LINKED_TO_WORK_ORDER;
        item.Version = Guid.NewGuid();
        return item.Code;
    }

    public async Task Finish(IncidentScope scope, Guid id, Guid orderId, string orderCode, bool closing,
        Func<Task<bool>> allReady)
    {
        var access = await Authorize(scope);
        if (!access.Supervise) throw new AccessDeniedException();
        var item = await db.Set<Incident>().FromSqlInterpolated($"""
            SELECT * FROM "Incident" WHERE "Id" = {id} AND "FactoryId" = {scope.Factory} FOR UPDATE
            """).SingleOrDefaultAsync() ?? throw new KeyNotFoundException();
        if (item.Status is not (LINKED_TO_WORK_ORDER or RESOLVED)) throw new ConflictException();
        // Only evaluate the sibling orders once the incident lock has been acquired.
        var from = item.Status;
        db.Record(scope.Actor, scope.Factory, "Incident", id, closing ? "ORDER_CLOSED" : "ORDER_COMPLETED");
        if (await allReady())
        {
            var expected = closing ? RESOLVED : LINKED_TO_WORK_ORDER;
            if (from != expected) throw new ConflictException();
            item.Status = closing ? CLOSED : RESOLVED;
        }
        item.Version = Guid.NewGuid();
        db.Add(new IncidentHistory
        {
            IncidentId = id, ActorId = scope.Actor, Actor = access.Username,
            Action = closing ? "ORDER_CLOSED" : "ORDER_COMPLETED", From = from.ToString(), To = item.Status.ToString(),
            Reason = closing ? "Corrective work order closed" : "Corrective work accepted",
            WorkOrderId = orderId, WorkOrderCode = orderCode
        });
    }

    private async Task Save(IncidentScope scope, Access access, Incident item, string action, string reason,
        IncidentStatus? next = null)
    {
        var previous = db.Entry(item).State == EntityState.Added ? null : item.Status.ToString();
        db.Record(scope.Actor, scope.Factory, "Incident", item.Id, action == "DISPOSITION" ? next.ToString()! : action);
        if (next.HasValue) item.Status = next.Value;
        item.Version = Guid.NewGuid();
        db.Add(new IncidentHistory
        {
            IncidentId = item.Id, ActorId = scope.Actor, Actor = access.Username, Action = action,
            From = previous, To = item.Status.ToString(), Reason = reason
        });
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException) { throw new ConflictException(); }
    }

    public async Task<IncidentSummary> Report(IncidentScope scope, ReportInput input)
    {
        var access = await Authorize(scope);
        if (!access.Report) throw new AccessDeniedException();
        var detected = Timestamp(input.DetectedAt);
        if (detected > DateTimeOffset.UtcNow || input.ProductionStopped == null) throw new ValidationException();
        var asset = await assets.Get(new AssetScope(scope.Actor, scope.Factory), input.AssetId);
        if (asset.Status == "Retired") throw new ConflictException();
        var item = new Incident
        {
            FactoryId = scope.Factory, AssetId = asset.Id, AssetName = asset.Name, AssetCode = asset.Code,
            Location = $"{asset.Area} / {asset.Line}", ReporterId = scope.Actor, Reporter = access.Username,
            DetectedAt = detected, ProductionStopped = input.ProductionStopped.Value,
            Description = Text(input.Description, 4000)
        };
        db.Add(item);
        await Save(scope, access, item, "REPORT", "Incident reported");
        return Summary(item);
    }

    private async Task<(Access, Incident)> Decision(IncidentScope scope, Guid id, Guid version, IncidentStatus target)
    {
        var access = await Authorize(scope);
        if (!access.Supervise) throw new AccessDeniedException();
        var item = await Find(scope, access, id);
        if (item.Version != version || !IncidentLifecycle.AllowsManual(item.Status, target))
            throw new ConflictException();
        return (access, item);
    }

    public async Task Triage(IncidentScope scope, Guid id, TriageInput input)
    {
        var (access, item) = await Decision(scope, id, input.Version, TRIAGED);
        var target = Timestamp(input.SlaTarget);
        if (target <= DateTimeOffset.UtcNow ||
            input.Category is not ("Mechanical" or "Electrical" or "Controls" or "Safety" or "Quality" or "Other") ||
            input.Priority is not ("Low" or "Medium" or "High" or "Critical")) throw new ValidationException();
        item.Category = input.Category;
        item.Priority = input.Priority;
        item.SlaTarget = target;
        item.Notes = Text(input.Notes, 2000);
        await Save(scope, access, item, "TRIAGE", item.Notes, TRIAGED);
    }

    public async Task Decide(IncidentScope scope, Guid id, DispositionInput input)
    {
        var outcome = input.Outcome switch
        {
            "REJECTED" when input.OriginalCode == null => REJECTED,
            "DUPLICATE" => DUPLICATE,
            _ => throw new ValidationException()
        };
        var (access, item) = await Decision(scope, id, input.Version, outcome);
        if (await Visible(scope, access).AnyAsync(i => i.OriginalId == id)) throw new ConflictException();
        if (outcome == DUPLICATE)
        {
            var code = Text(input.OriginalCode ?? "", 64).ToUpperInvariant();
            var original = await Visible(scope, access).SingleOrDefaultAsync(i => i.Code == code && i.AssetId == item.AssetId)
                ?? throw new KeyNotFoundException();
            if (original.Id == id || !IncidentLifecycle.Open(original.Status)) throw new ConflictException();
            // Serialize competing links and dispositions on both records, including reciprocal links.
            original.Version = Guid.NewGuid();
            item.OriginalId = original.Id;
        }
        await Save(scope, access, item, "DISPOSITION", Text(input.Reason, 1000), outcome);
    }

    public async Task<Guid> Upload(IncidentScope scope, Guid id, string? mediaType, Stream data, CancellationToken cancellation)
    {
        var access = await Authorize(scope);
        var item = await Find(scope, access, id);
        if (!access.Report || item.ReporterId != scope.Actor) throw new AccessDeniedException();
        if (item.Status != REPORTED || await db.Set<IncidentPhoto>().CountAsync(p => p.IncidentId == id, cancellation) >= 5)
            throw new ConflictException();
        var photo = new IncidentPhoto { IncidentId = id, Bytes = await PhotoDecoder.Read(mediaType, data, cancellation) };
        db.Add(photo);
        await Save(scope, access, item, "PHOTO", "Photo attached");
        return photo.Id;
    }

    public async Task<byte[]> Download(IncidentScope scope, Guid id, Guid photoId)
    {
        var visible = Visible(scope, await Authorize(scope));
        return await db.Set<IncidentPhoto>().Where(p => p.IncidentId == id && p.Id == photoId &&
            visible.Any(i => i.Id == p.IncidentId)).Select(p => p.Bytes).SingleOrDefaultAsync()
            ?? throw new KeyNotFoundException();
    }
}
