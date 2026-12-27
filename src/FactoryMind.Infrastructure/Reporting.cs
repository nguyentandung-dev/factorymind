using System.ComponentModel.DataAnnotations;
using FactoryMind.Application.Administration;
using FactoryMind.Application.Identity;
using FactoryMind.Domain.SpareParts;
using FactoryMind.Domain.WorkOrders;
using FactoryMind.Infrastructure.Incidents;
using FactoryMind.Infrastructure.Maintenance;
using FactoryMind.Infrastructure.Persistence;
using FactoryMind.Infrastructure.SpareParts;
using FactoryMind.Infrastructure.WorkOrders;
using Microsoft.EntityFrameworkCore;

namespace FactoryMind.Infrastructure;

public sealed class Reporting(FactoryMindDbContext db, IAccounts accounts, TimeProvider clock)
{
    private static DateTimeOffset Midnight(DateOnly date) => new(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

    private async Task<IQueryable<Notice>> Inbox(Guid actor)
    {
        var factories = (await accounts.FactoriesAsync(actor)).Select(f => f.Id).ToArray();
        return db.Set<Notice>().Where(n => n.Recipient == actor && factories.Contains(n.Factory));
    }

    public async Task<object> Notifications(Guid actor, long? before, bool unread)
    {
        var query = await Inbox(actor);
        if (unread) query = query.Where(n => !n.Read);
        if (before.HasValue) query = query.Where(n => n.Id < before.Value);
        return await query.OrderByDescending(n => n.Id).Take(50)
            .Select(n => new { n.Id, n.Factory, n.EntityId, n.At, n.Kind, n.Read }).ToArrayAsync();
    }

    public async Task Mark(Guid actor, long id, bool read)
    {
        if (await (await Inbox(actor)).Where(n => n.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.Read, read)) == 0) throw new KeyNotFoundException();
    }

    public async Task<object> Audit(Guid? factory, Guid? actor, string? action, string? entity,
        Guid? entityId, DateOnly? from, DateOnly? to, long? before, int size)
    {
        if (size is < 1 or > 100 || from > to || to == DateOnly.MaxValue || before <= 0 ||
            action?.Length > 64 || entity?.Length > 64) throw new ValidationException();
        var rows = db.Set<AuditEntry>().AsNoTracking();
        if (factory.HasValue) rows = rows.Where(a => a.Factory == factory);
        if (actor.HasValue) rows = rows.Where(a => a.Actor == actor);
        if (entityId.HasValue) rows = rows.Where(a => a.EntityId == entityId);
        if (entity != null) rows = rows.Where(a => a.Entity == entity);
        if (action != null) rows = rows.Where(a => a.Action == action);
        if (from.HasValue) rows = rows.Where(a => a.At >= Midnight(from.Value));
        if (to.HasValue) rows = rows.Where(a => a.At < Midnight(to.Value.AddDays(1)));
        if (before.HasValue) rows = rows.Where(a => a.Id < before.Value);
        return await rows.OrderByDescending(a => a.Id).Take(size).ToArrayAsync();
    }

    public async Task<object> Dashboard(Guid actor, Guid factory, DateOnly from, DateOnly to)
    {
        if ((await accounts.FactoriesAsync(actor, factory, "Manager")).Length == 0) throw new AccessDeniedException();
        if (from > to || to == DateOnly.MaxValue) throw new ValidationException();
        var start = Midnight(from);
        var end = Midnight(to.AddDays(1));
        var now = clock.GetUtcNow();
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead);
        var orders = db.Set<WorkOrder>().Where(w => w.FactoryId == factory);
        var confirmed = orders.Where(w => w.Status == OrderStatus.COMPLETED || w.Status == OrderStatus.CLOSED);
        var accepted = confirmed.Where(w => db.Set<WorkOrderHistory>().Any(h =>
            h.WorkOrderId == w.Id && h.Action == "ACCEPT" && h.At >= start && h.At < end));
        var repairs = accepted.Where(w => !db.Set<MaintenanceOccurrence>().Any(m => m.OrderId == w.Id));
        var times = db.Set<WorkInterval>();
        var stops = times.Where(t => t.Kind == "downtime");
        var repairHours = await repairs.Select(w => stops.Where(t => t.WorkOrderId == w.Id)
            .Select(t => (double?)(t.End - t.Start).TotalHours).Sum()).ToArrayAsync();
        var missing = await repairs.AnyAsync(w => !stops.Any(t => t.WorkOrderId == w.Id));

        // PostgreSQL multiranges merge nested, adjacent and overlapping intervals before summing.
        var downtime = await db.Database.SqlQuery<double?>($"""
            SELECT sum(extract(epoch FROM upper(span) - lower(span)) / 3600)::float8 AS "Value"
            FROM (
                SELECT unnest(range_agg(tstzrange(greatest(t."Start", {start}), least(t."End", {end}), '[)'))) span
                FROM "WorkInterval" t JOIN "WorkOrder" w ON w."Id" = t."WorkOrderId"
                WHERE w."FactoryId" = {factory} AND w."Status" IN ('COMPLETED','CLOSED')
                  AND t."Kind" = 'downtime' AND t."Start" < {end} AND t."End" > {start}
                GROUP BY w."AssetId"
            ) merged
            """).SingleAsync();
        var labor = await times.Where(t => t.Kind == "labor" && accepted.Any(w => w.Id == t.WorkOrderId))
            .Include(t => t.Rate).AsNoTracking().ToArrayAsync();
        var costs = await db.Set<StockMovement>().Where(m => accepted.Any(w => w.Id == m.OrderId))
            .GroupBy(m => m.Currency).Select(g => new { Currency = g.Key, Amount = g.Sum(m => -m.Delta * m.UnitCost) })
            .ToDictionaryAsync(c => c.Currency, c => c.Amount);
        foreach (var t in labor)
            if (t.Rate is { } rate)
                costs[rate.Currency] = costs.GetValueOrDefault(rate.Currency) + Inventory.Labor(t.End - t.Start, rate.HourlyRate);

        return new
        {
            Incidents = await db.Set<Incident>().CountAsync(i => i.FactoryId == factory && i.ReportedAt >= start && i.ReportedAt < end),
            WorkOrders = await orders.CountAsync(w => w.CreatedAt >= start && w.CreatedAt < end),
            Overdue = await orders.CountAsync(w => w.DueAt >= start && w.DueAt < end && w.DueAt < now &&
                w.Status != OrderStatus.COMPLETED && w.Status != OrderStatus.CLOSED),
            DowntimeHours = downtime,
            MttrHours = missing || repairHours.Length == 0 ? null : repairHours.Average(),
            MtbfHours = (double?)null,
            Costs = labor.Any(t => t.Rate == null) || costs.Count == 0 ? null : costs
        };
    }
}
