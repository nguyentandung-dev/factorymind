using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using FactoryMind.Application.Administration;
using FactoryMind.Application.Assets.Contracts;
using FactoryMind.Application.Incidents.Contracts;
using FactoryMind.Application.WorkOrders.Contracts;
using FactoryMind.Domain.WorkOrders;
using FactoryMind.Infrastructure.Identity;
using FactoryMind.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FactoryMind.Infrastructure.WorkOrders;

internal sealed partial class OrderDirectory(FactoryMindDbContext db, IAssets assets, IIncidentLinks incidents) : IWorkOrders
{
    private sealed record Access(bool Supervisor, bool Technician, string Username);

    private async Task<Access> Authorize(OrderScope scope, bool supervisorOnly = false)
    {
        var grants = await (from grant in db.Set<FactoryGrant>()
                            join role in db.Roles on grant.RoleId equals role.Id
                            join user in db.Users on grant.UserId equals user.Id
                            join site in db.Set<Factory>() on grant.FactoryId equals site.Id
                            where grant.UserId == scope.Actor && grant.FactoryId == scope.Factory &&
                                site.Active && site.Company.Active && !EF.Property<bool>(user, "Disabled")
                            select new { role.Name, user.UserName }).ToArrayAsync();
        if (grants.Length == 0) throw new KeyNotFoundException();
        var access = new Access(grants.Any(g => g.Name == "Supervisor"), grants.Any(g => g.Name == "Technician"),
            grants[0].UserName!);
        if (!access.Supervisor && (supervisorOnly || !access.Technician)) throw new AccessDeniedException();
        return access;
    }

    private IQueryable<WorkOrder> Visible(OrderScope scope, Access access, bool mine = false)
    {
        var orders = db.Set<WorkOrder>().Where(o => o.FactoryId == scope.Factory);
        if (mine && !access.Technician) throw new AccessDeniedException();
        return access.Supervisor && !mine ? orders : orders.Where(o => o.TechnicianId == scope.Actor);
    }

    private static OrderInfo Info(WorkOrder o) => new(o.Id, o.Code, o.FactoryId, o.AssetId, o.AssetCode, o.AssetName,
        o.IncidentId, o.IncidentCode, o.Title, o.Description, o.Priority, o.DueAt, o.Status.ToString(),
        o.TechnicianId, o.Technician, o.Version, o.CreatedAt, Source(o));

    public async Task<Page<OrderInfo>> List(OrderScope scope, bool mine, int page, int size)
    {
        var query = Visible(scope, await Authorize(scope), mine).AsNoTracking();
        if (page is < 1 or > 1000000 || size is < 1 or > 100) throw new ValidationException();
        var rows = await query.OrderBy(o => o.DueAt).ThenBy(o => o.Id)
            .Skip((page - 1) * size).Take(size).ToArrayAsync();
        return new(rows.Select(Info).ToArray(), await query.CountAsync());
    }

    public async Task<OrderDetails> Get(OrderScope scope, Guid id)
    {
        await using var snapshot = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead);
        var access = await Authorize(scope);
        var item = await Visible(scope, access).SingleOrDefaultAsync(o => o.Id == id)
            ?? throw new KeyNotFoundException();
        var history = await db.Set<WorkOrderHistory>().Where(h => h.WorkOrderId == id).OrderByDescending(h => h.Id)
            .Select(h => new OrderEvent(h.Action, h.ActorId, h.Actor, h.At, h.From, h.To, h.PreviousId,
                h.Previous, h.TechnicianId, h.Technician, h.Reason)).ToArrayAsync();
        var execution = await ExecutionDetails(item, access.Supervisor, scope.Actor);
        await snapshot.CommitAsync();
        return new(Info(item), history, execution);
    }

    private static string Text(string value, int limit)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > limit || value.Contains('\0'))
            throw new ValidationException();
        return value.Trim();
    }

    private static DateTimeOffset Deadline(string value)
    {
        var formats = new[] { "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'" };
        if (!DateTimeOffset.TryParseExact(value, formats, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var due) || due <= DateTimeOffset.UtcNow)
            throw new ValidationException();
        return due;
    }

    public async Task<(OrderInfo Order, bool Created)> Create(OrderScope scope, string key, NewOrder input, bool aiConfirmed = false)
    {
        var access = await Authorize(scope, true);
        if (string.IsNullOrWhiteSpace(key) || key.Length > 128 ||
            key.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.' or ':')))
            throw new ValidationException();
        var payload = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input)));
        await using var transaction = await db.Database.BeginTransactionAsync();
        // Concurrent retries must observe the winning transaction before checking mutable business rules.
        var request = $"corrective:{scope.Factory}:{scope.Actor}:{key}";
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({request}, 0))");
        var existing = await db.Set<WorkOrder>().SingleOrDefaultAsync(o => o.FactoryId == scope.Factory &&
            o.CreatorId == scope.Actor && o.RequestKey == key);
        if (existing != null)
        {
            if (existing.RequestPayload != payload) throw new ConflictException();
            await transaction.CommitAsync();
            return (Info(existing), false);
        }

        if (input.Priority is not ("Low" or "Medium" or "High" or "Critical")) throw new ValidationException();
        var asset = await assets.Get(new AssetScope(scope.Actor, scope.Factory), input.AssetId);
        if (asset.Status == "Retired") throw new ConflictException();
        var order = new WorkOrder
        {
            FactoryId = scope.Factory, CreatorId = scope.Actor, AssetId = asset.Id, AssetCode = asset.Code,
            AssetName = asset.Name, IncidentId = input.IncidentId, RequestKey = key, RequestPayload = payload,
            Title = Text(input.Title, 160), Description = Text(input.Description, 4000),
            Priority = input.Priority, DueAt = Deadline(input.DueAt)
        };
        if (input.IncidentId is Guid source)
            order.IncidentCode = await incidents.Link(new IncidentScope(scope.Actor, scope.Factory), source,
                asset.Id, order.Id, order.Code);
        if (aiConfirmed) db.Record(scope.Actor, scope.Factory, "WorkOrder", order.Id, "AI_CONFIRM");
        db.Add(order);
        await Save(scope, access, order, "CREATE", null);
        await transaction.CommitAsync();
        return (Info(order), true);
    }

    private IQueryable<Technician> Eligible(Guid factoryId, Guid? technicianId = null) =>
        from grant in db.Set<FactoryGrant>()
        join role in db.Roles on grant.RoleId equals role.Id
        join user in db.Users on grant.UserId equals user.Id
        where grant.FactoryId == factoryId && role.Name == "Technician" && (!technicianId.HasValue || user.Id == technicianId) &&
            !EF.Property<bool>(user, "Disabled") &&
            (!user.LockoutEnabled || user.LockoutEnd == null || user.LockoutEnd <= DateTimeOffset.UtcNow)
        orderby user.UserName
        select new Technician(user.Id, user.UserName!);

    public async Task<Technician[]> Technicians(OrderScope scope)
    {
        await Authorize(scope, true);
        return await Eligible(scope.Factory).ToArrayAsync();
    }

    private async Task<WorkOrder?> Current(OrderScope scope, Access access, Guid id, Guid version,
        string action, object input, string key)
    {
        var order = await db.Set<WorkOrder>().FromSqlInterpolated($"""
            SELECT * FROM "WorkOrder" WHERE "Id" = {id} AND "FactoryId" = {scope.Factory} FOR UPDATE
            """).SingleOrDefaultAsync() ?? throw new KeyNotFoundException();
        if (!access.Supervisor && order.TechnicianId != scope.Actor) throw new KeyNotFoundException();
        if (key.Length > 0 || action is not ("approve" or "assign"))
        {
            if (string.IsNullOrWhiteSpace(key) || key.Length > 128 ||
                key.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.' or ':')))
                throw new ValidationException();
            var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { action, input })));
            var receipt = await db.Set<OrderReceipt>().FindAsync(id, scope.Actor, key);
            if (receipt != null)
            {
                if (receipt.Fingerprint != fingerprint) throw new ConflictException();
                return null;
            }
            db.Add(new OrderReceipt { WorkOrderId = id, ActorId = scope.Actor, Key = key, Fingerprint = fingerprint });
        }
        if (order.Version != version) throw new ConflictException();
        var asset = await assets.Get(new AssetScope(scope.Actor, scope.Factory), order.AssetId);
        if (asset.Status == "Retired") throw new ConflictException();
        return order;
    }

    public async Task Approve(OrderScope scope, Guid id, Approval input, string key)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var access = await Authorize(scope, true);
        var order = await Current(scope, access, id, input.Version, "approve", input, key);
        if (order == null) return;
        if (!CorrectiveLifecycle.CanApprove(order.Status)) throw new ConflictException();
        var from = order.Status;
        order.Status = OrderStatus.APPROVED;
        await Save(scope, access, order, "APPROVE", from);
        await transaction.CommitAsync();
    }

    public async Task Assign(OrderScope scope, Guid id, AssignOrder input, string key)
    {
        var access = await Authorize(scope, true);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var order = await Current(scope, access, id, input.Version, "assign", input, key);
        if (order == null) return;
        if (!CorrectiveLifecycle.CanAssign(order.Status, order.TechnicianId, input.TechnicianId))
            throw new ConflictException();
        // Access changes and account disabling take an exclusive lock on this same user row.
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT "Id" FROM "AspNetUsers" WHERE "Id" = {input.TechnicianId} FOR SHARE""");
        var technician = await Eligible(scope.Factory, input.TechnicianId).SingleOrDefaultAsync()
            ?? throw new KeyNotFoundException();
        var previousId = order.TechnicianId;
        var previous = order.Technician;
        var reason = previousId == null && input.Reason == null ? null : Text(input.Reason ?? "", 1000);
        var from = order.Status;
        order.TechnicianId = technician.Id;
        order.Technician = technician.Username;
        order.Status = OrderStatus.ASSIGNED;
        await Save(scope, access, order, previousId == null ? "ASSIGN" : "REASSIGN", from, previousId, previous, reason);
        await transaction.CommitAsync();
    }

    private async Task Save(OrderScope scope, Access access, WorkOrder order, string action, OrderStatus? from,
        Guid? previousId = null, string? previous = null, string? reason = null)
    {
        order.Version = Guid.NewGuid();
        db.Record(scope.Actor, scope.Factory, "WorkOrder", order.Id, action);
        db.Add(new WorkOrderHistory
        {
            WorkOrderId = order.Id, Action = action, ActorId = scope.Actor, Actor = access.Username,
            From = from?.ToString(), To = order.Status.ToString(), PreviousId = previousId, Previous = previous,
            TechnicianId = order.TechnicianId, Technician = order.Technician, Reason = reason
        });
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException) { throw new ConflictException(); }
    }
}
