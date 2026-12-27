using System.ComponentModel.DataAnnotations;
using System.Globalization;
using FactoryMind.Application.Administration;
using FactoryMind.Application.Assets.Contracts;
using FactoryMind.Application.Incidents.Contracts;
using FactoryMind.Application.WorkOrders.Contracts;
using FactoryMind.Domain.WorkOrders;
using Microsoft.EntityFrameworkCore;
using static FactoryMind.Domain.WorkOrders.OrderStatus;

namespace FactoryMind.Infrastructure.WorkOrders;

internal sealed partial class OrderDirectory
{
    private static readonly string[] StandardChecks = ["Carry out corrective work", "Verify the result"];

    private static TimeTotals Totals(IEnumerable<IntervalInfo> entries)
    {
        var labor = entries.Where(e => e.Kind == "labor").Sum(e => (e.End - e.Start).TotalSeconds);
        var downtime = TimeWindow.Union(entries.Where(e => e.Kind == "downtime")
            .Select(e => new TimeWindow(e.Start, e.End)));
        return new(labor, downtime.TotalSeconds);
    }

    private async Task<ExecutionInfo> ExecutionDetails(WorkOrder order, bool supervisor, Guid actor)
    {
        var checks = await db.Set<WorkCheck>().Where(c => c.WorkOrderId == order.Id).OrderBy(c => c.Label)
            .Select(c => new CheckInfo(c.Id, c.Label, c.Required, c.Done)).ToArrayAsync();
        var times = await db.Set<WorkInterval>().Where(t => t.WorkOrderId == order.Id).OrderBy(t => t.Start)
            .Select(t => new IntervalInfo(t.Id, t.Kind, t.Start, t.End, t.ActorId)).ToArrayAsync();
        var confirmed = order.Status is COMPLETED or CLOSED ? Totals(times) : new TimeTotals(0, 0);
        TimeTotals? asset = null;
        if (supervisor)
        {
            var entries = await (from t in db.Set<WorkInterval>()
                                 join o in db.Set<WorkOrder>() on t.WorkOrderId equals o.Id
                                 where o.FactoryId == order.FactoryId && o.AssetId == order.AssetId &&
                                     (o.Status == COMPLETED || o.Status == CLOSED)
                                 select new IntervalInfo(t.Id, t.Kind, t.Start, t.End, t.ActorId)).ToArrayAsync();
            asset = Totals(entries);
        }
        return new(order.Progress, order.Summary, order.Outcome, order.RootCause, checks, times, confirmed,
            asset, supervisor && order.TechnicianId != actor);
    }

    private static DateTimeOffset Instant(string? value)
    {
        var formats = new[] { "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'" };
        if (!DateTimeOffset.TryParseExact(value, formats, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var at) || at == default)
            throw new ValidationException();
        // PostgreSQL timestamp precision is one microsecond.
        return at.AddTicks(-(at.Ticks % 10));
    }

    private async Task<string> RecordTime(WorkOrder order, Guid actor, string kind, WorkCommand input)
    {
        var interval = new TimeWindow(Instant(input.Start), Instant(input.End));
        if (!interval.Valid(DateTimeOffset.UtcNow)) throw new ValidationException();
        var entries = db.Set<WorkInterval>().Where(t => t.Kind == kind);
        if (kind == "labor")
        {
            var resource = $"labor:{actor}";
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({resource}, 0))");
            entries = entries.Where(t => t.ActorId == actor);
        }
        else entries = entries.Where(t => t.WorkOrderId == order.Id);
        if (await entries.AnyAsync(t => t.Start < interval.End && interval.Start < t.End)) throw new ConflictException();
        db.Add(new WorkInterval
        {
            RateId = kind == "labor" ? await db.Set<LaborRate>().Where(r => r.FactoryId == order.FactoryId)
                .OrderByDescending(r => r.Id).Select(r => (long?)r.Id).FirstOrDefaultAsync() : null,
            WorkOrderId = order.Id, ActorId = actor, Kind = kind, Start = interval.Start, End = interval.End
        });
        return $"{kind}: {interval.Start:O} – {interval.End:O}";
    }

    private async Task Finish(OrderScope scope, WorkOrder order, bool closing)
    {
        if (order.IncidentId is Guid incident)
        {
            var others = db.Set<WorkOrder>().Where(o => o.FactoryId == scope.Factory &&
                o.IncidentId == incident && o.Id != order.Id);
            await incidents.Finish(new IncidentScope(scope.Actor, scope.Factory), incident, order.Id, order.Code,
                closing, async () => !await others.AnyAsync(o => o.Status != CLOSED && (closing || o.Status != COMPLETED)));
        }
        var description = closing ? "Closed" : "Completed";
        await assets.RecordMaintenance(new AssetScope(scope.Actor, scope.Factory), order.AssetId,
            $"{description} {order.Code} · {order.Title}");
    }

    public async Task Execute(OrderScope scope, Guid id, string action, WorkCommand input, string key)
    {
        var supervisory = action is "add-check" or "reject" or "accept" or "close";
        await using var transaction = await db.Database.BeginTransactionAsync();
        // Coordinate grant changes and disabling with command authorization.
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT "Id" FROM "AspNetUsers" WHERE "Id" = {scope.Actor} FOR SHARE""");
        var access = await Authorize(scope, supervisory);
        if (!supervisory && (!access.Technician || !await Eligible(scope.Factory, scope.Actor).AnyAsync()))
            throw new AccessDeniedException();
        var order = await Current(scope, access, id, input.Version, action, input, key);
        if (order == null) return;
        if ((!supervisory && order.TechnicianId != scope.Actor) ||
            (supervisory && action != "add-check" && order.TechnicianId == scope.Actor))
            throw new AccessDeniedException();
        var from = order.Status;
        var next = CorrectiveLifecycle.Next(from, action) ?? throw new ConflictException();
        var checks = db.Set<WorkCheck>().Where(c => c.WorkOrderId == id);
        string? detail = null;
        switch (action)
        {
            case "add-check":
                var label = Text(input.Label ?? "", 160);
                if (StandardChecks.Contains(label, StringComparer.OrdinalIgnoreCase) ||
                    await checks.AnyAsync(c => c.Label == label) || await checks.CountAsync() >= 48)
                    throw new ConflictException();
                db.Add(new WorkCheck { WorkOrderId = id, Label = label, Required = input.Required ?? true });
                detail = label;
                break;
            case "start":
                if (from == ASSIGNED && Source(order) == null)
                    foreach (var text in StandardChecks)
                        db.Add(new WorkCheck { WorkOrderId = id, Label = text, Required = true });
                break;
            case "hold":
            case "resume":
                detail = Text(input.Reason ?? "", 1000);
                break;
            case "check":
                var check = await checks.SingleOrDefaultAsync(c => c.Id == input.ItemId) ?? throw new KeyNotFoundException();
                if (check.Done == input.Done) throw new ConflictException();
                check.Done = input.Done ?? throw new ValidationException();
                detail = (check.Done ? "Checked " : "Unchecked ") + check.Label;
                break;
            case "progress":
                if (input.Progress is null or < 0 or > 100) throw new ValidationException();
                order.Progress = input.Progress.Value;
                detail = $"{order.Progress}%";
                break;
            case "note":
                detail = Text(input.Note ?? "", 2000);
                break;
            case "labor":
            case "downtime":
                detail = await RecordTime(order, scope.Actor, action, input);
                break;
            case "remove-time":
                var entry = await db.Set<WorkInterval>().SingleOrDefaultAsync(t =>
                    t.Id == input.ItemId && t.WorkOrderId == id && t.ActorId == scope.Actor) ?? throw new KeyNotFoundException();
                detail = $"{entry.Kind}: {entry.Start:O} – {entry.End:O} · {Text(input.Reason ?? "", 1000)}";
                db.Remove(entry);
                break;
            case "submit":
                if (await checks.AnyAsync(c => c.Required && !c.Done)) throw new ConflictException();
                order.Progress = 100;
                detail = order.Summary = Text(input.Summary ?? "", 4000);
                break;
            case "reject":
                detail = Text(input.Reason ?? "", 1000);
                foreach (var c in await checks.Where(c => c.Required).ToArrayAsync()) c.Done = false;
                order.Progress = 0;
                break;
            case "accept":
                order.Outcome = Text(input.Outcome ?? "", 2000);
                order.RootCause = Text(input.RootCause ?? "", 2000);
                detail = $"Outcome: {order.Outcome} · Root cause: {order.RootCause}";
                await Finish(scope, order, false);
                break;
            case "close":
                detail = Text(input.Reason ?? "", 1000);
                await Finish(scope, order, true);
                break;
        }
        order.Status = next;
        await Save(scope, access, order, action.ToUpperInvariant(), from, reason: detail);
        await transaction.CommitAsync();
    }
}
