using System.Text.Json;
using FactoryMind.Application.Maintenance.Contracts;
using FactoryMind.Application.WorkOrders.Contracts;
using FactoryMind.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FactoryMind.Infrastructure.Maintenance;

internal sealed class Generation(FactoryMindDbContext db, IScheduledOrders orders, TimeProvider clock) : IGeneration
{
    internal const int Limit = 4;

    public async Task<bool> RunNext(CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        var now = clock.GetUtcNow();
        var token = Guid.NewGuid();
        Guid id;
        // Commit the attempt separately. Even a crash or deferred commit failure consumes a bounded lease.
        await using (var claim = await db.Database.BeginTransactionAsync(cancellation))
        {
            var candidate = await db.Set<MaintenancePlan>().FromSqlInterpolated($"""
                SELECT * FROM "MaintenancePlan"
                WHERE "Active" AND "Attempts" < {Limit} AND "AvailableAt" <= {now}
                ORDER BY "AvailableAt", "Id" LIMIT 1 FOR UPDATE SKIP LOCKED
                """).SingleOrDefaultAsync(cancellation);
            if (candidate == null) return false;
            id = candidate.Id;
            candidate.Claim = token;
            candidate.AvailableAt = now.AddMinutes(1 << candidate.Attempts);
            candidate.Attempts++;
            await db.SaveChangesAsync(cancellation);
            await claim.CommitAsync(cancellation);
        }
        db.ChangeTracker.Clear();
        await using var tx = await db.Database.BeginTransactionAsync(cancellation);
        var plan = await db.Set<MaintenancePlan>().FromSqlInterpolated($"""
            SELECT * FROM "MaintenancePlan" WHERE "Id" = {id} AND "Active" AND "Claim" = {token} FOR UPDATE
            """).SingleOrDefaultAsync(cancellation);
        if (plan == null) return true; // A pause, edit or replacement lease won the race.
        var rule = plan.Rule();
        var day = plan.Next;
        var scheduled = rule.Midnight(day);
        var due = rule.Deadline(day);
        var order = await orders.Stage(new(plan.OwnerId, plan.FactoryId),
            new(plan.Id, day, plan.AssetId, plan.Title, plan.Checklist, scheduled, due, now), cancellation);
        db.Add(new MaintenanceOccurrence
        {
            PlanId = id, Day = day, OrderId = order, ScheduledAt = scheduled, DueAt = due,
            Snapshot = JsonSerializer.Serialize(plan.Settings())
        });
        plan.Last = day;
        plan.ScheduleNext(rule, day.AddDays(1));
        await db.SaveChangesAsync(cancellation);
        await tx.CommitAsync(cancellation);
        return true;
    }
}
