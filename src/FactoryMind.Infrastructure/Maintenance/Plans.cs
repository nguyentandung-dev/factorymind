using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using FactoryMind.Application.Administration;
using FactoryMind.Application.Assets.Contracts;
using FactoryMind.Application.Maintenance.Contracts;
using FactoryMind.Application.WorkOrders.Contracts;
using FactoryMind.Domain.Maintenance;
using FactoryMind.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FactoryMind.Infrastructure.Maintenance;

internal sealed class Plans(FactoryMindDbContext db, IAssets assets, IScheduledOrders orders, TimeProvider clock) : IPlans
{
    private static Schedule Validate(PlanInput input)
    {
        if (input.Start.Year is < 2000 or > 2200 || input.Interval is < 1 or > 365 ||
            input.Frequency is not ("Daily" or "Weekly" or "Monthly") || input.DueDays is < 0 or > 365 ||
            string.IsNullOrWhiteSpace(input.Title) || input.Title.Length > 160 || input.Title.Contains('\0') ||
            input.Checklist is not { Length: >= 1 and <= 46 } ||
            input.Checklist.Any(s => string.IsNullOrWhiteSpace(s) || s.Length > 160 || s.Contains('\0')) ||
            string.IsNullOrWhiteSpace(input.TimeZone) || input.TimeZone.Length > 100 ||
            !TimeZoneInfo.TryFindSystemTimeZoneById(input.TimeZone, out var zone) ||
            !(zone.HasIanaId || input.TimeZone == "UTC")) throw new ValidationException();
        var labels = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Carry out corrective work", "Verify the result" };
        if (input.Checklist.Any(s => !labels.Add(s.Trim()))) throw new ValidationException();
        return new(input.Start, input.Frequency, input.Interval, zone, input.DueDays);
    }

    private PlanInfo Info(MaintenancePlan p) => new(p.Id, p.Asset, p.Settings(), p.Next, p.Attempts,
        p.Attempts >= Generation.Limit && p.AvailableAt <= clock.GetUtcNow());

    public async Task<PlanInfo> Save(OrderScope scope, Guid? id, PlanInput input)
    {
        var actor = await orders.Supervisor(scope);
        var rule = Validate(input);
        await using var tx = await db.Database.BeginTransactionAsync();
        MaintenancePlan plan;
        if (id.HasValue)
        {
            var locked = db.Set<MaintenancePlan>().FromSqlInterpolated($"""
                SELECT * FROM "MaintenancePlan" WHERE "Id" = {id.Value} AND "FactoryId" = {scope.Factory} FOR UPDATE
                """);
            plan = await locked.SingleOrDefaultAsync() ?? throw new KeyNotFoundException();
            // A worker can advance the cursor between two saves in a long-lived scope.
            await db.Entry(plan).ReloadAsync();
            if (plan.Version != input.Version || plan.AssetId != input.AssetId) throw new ConflictException();
        }
        else
        {
            if (input.Version != null) throw new ValidationException();
            plan = new MaintenancePlan { FactoryId = scope.Factory, AssetId = input.AssetId };
            db.Add(plan);
        }
        if (!id.HasValue || input.Active)
        {
            var asset = await assets.Get(new AssetScope(scope.Actor, scope.Factory), input.AssetId);
            if (asset.Status == "Retired") throw new ConflictException();
            plan.Asset = $"{asset.Code} · {asset.Name}";
        }
        var now = clock.GetUtcNow();
        var today = rule.LocalDay(now);
        if (id.HasValue && !plan.Active && input.Active) plan.ResumedOn = today;
        var from = plan.ResumedOn ?? input.Start;
        if (plan.Last is DateOnly last && last >= from) from = last.AddDays(1);
        plan.ScheduleNext(rule, from);
        plan.Title = input.Title.Trim();
        plan.TimeZone = input.TimeZone;
        plan.Frequency = input.Frequency;
        plan.Start = input.Start;
        plan.Interval = input.Interval;
        plan.DueDays = input.DueDays;
        plan.Active = input.Active;
        plan.Checklist = input.Checklist.Select(s => s.Trim()).ToArray();
        plan.OwnerId = scope.Actor;
        plan.Version = Guid.NewGuid();
        db.Record(scope.Actor, scope.Factory, "MaintenancePlan", plan.Id, id == null ? "CREATE" : plan.Active ? "UPDATE" : "PAUSE");
        db.Add(new PlanRevision { PlanId = plan.Id, ActorId = scope.Actor, Actor = actor, At = now,
            Snapshot = JsonSerializer.Serialize(plan.Settings()) });
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return Info(plan);
    }

    public async Task<Revision[]> History(OrderScope scope, Guid id)
    {
        await orders.Supervisor(scope);
        if (!await db.Set<MaintenancePlan>().AnyAsync(p => p.FactoryId == scope.Factory && p.Id == id))
            throw new KeyNotFoundException();
        var rows = await db.Set<PlanRevision>().Where(h => h.PlanId == id).OrderByDescending(h => h.Id).ToArrayAsync();
        return rows.Select(h => new Revision(h.Actor, h.At, JsonSerializer.Deserialize<PlanInput>(h.Snapshot)!)).ToArray();
    }

    public async Task<MaintenanceMonth> Month(OrderScope scope, DateOnly month, Guid? assetId)
    {
        await orders.Supervisor(scope);
        if (month.Day != 1 || month.Year is < 2000 or > 2250) throw new ValidationException();
        var end = month.AddMonths(1);
        var now = clock.GetUtcNow();
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead);
        var plans = await db.Set<MaintenancePlan>().AsNoTracking().Where(p => p.FactoryId == scope.Factory &&
            (!assetId.HasValue || p.AssetId == assetId)).OrderBy(p => p.Title).ToArrayAsync();
        var index = plans.ToDictionary(p => p.Id);
        var ids = index.Keys.ToArray();
        var occurrences = await db.Set<MaintenanceOccurrence>().Where(o => ids.Contains(o.PlanId) &&
            o.Day >= month && o.Day < end).ToArrayAsync();
        var statuses = await orders.Statuses(scope.Factory, occurrences.Select(o => o.OrderId).ToArray());
        var items = new List<CalendarEntry>();
        foreach (var o in occurrences)
        {
            var snapshot = JsonSerializer.Deserialize<PlanInput>(o.Snapshot)!;
            var status = statuses[o.OrderId];
            items.Add(new(o.PlanId, snapshot.Title, index[o.PlanId].Asset, o.Day, snapshot.TimeZone,
                o.DueAt, o.OrderId, status, Schedule.Indicator(status, o.DueAt, now)));
        }
        foreach (var plan in plans.Where(p => p.Active && p.Next < end))
        {
            var rule = plan.Rule();
            for (var day = rule.OnOrAfter(plan.Next > month ? plan.Next : month); day < end;
                day = rule.OnOrAfter(day.AddDays(1)))
            {
                var due = rule.Deadline(day);
                items.Add(new(plan.Id, plan.Title, plan.Asset, day, plan.TimeZone, due, null,
                    "PLANNED", Schedule.Indicator("PLANNED", due, now)));
            }
        }
        await tx.CommitAsync();
        return new(plans.Select(Info).ToArray(), items.OrderBy(i => i.Day).ThenBy(i => i.Title).ToArray());
    }
}
