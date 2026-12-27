using FactoryMind.Application.Administration;
using FactoryMind.Application.WorkOrders.Contracts;
using FactoryMind.Domain.WorkOrders;
using Microsoft.EntityFrameworkCore;

namespace FactoryMind.Infrastructure.WorkOrders;

internal sealed partial class OrderDirectory : IMaterialsOrders
{
    public async Task<MaterialsOrder> Inspect(OrderScope scope, Guid id, bool forUpdate)
    {
        var access = await Authorize(scope);
        var order = forUpdate
            ? await db.Set<WorkOrder>().FromSqlInterpolated($"""
                SELECT * FROM "WorkOrder" WHERE "FactoryId" = {scope.Factory} AND "Id" = {id} FOR UPDATE
                """).SingleOrDefaultAsync()
            : await Visible(scope, access).AsNoTracking().SingleOrDefaultAsync(o => o.Id == id);
        if (order == null || (!access.Supervisor && order.TechnicianId != scope.Actor)) throw new KeyNotFoundException();
        return new(order.AssetId, order.Status.ToString(), order.Version, access.Supervisor);
    }

    public Task<RateInfo[]> Rates(Guid factoryId) => db.Set<LaborRate>().Where(r => r.FactoryId == factoryId)
        .OrderByDescending(r => r.Id).Select(r => new RateInfo(r.Id, r.ActorId, r.At, r.HourlyRate, r.Currency)).ToArrayAsync();

    public async Task SetRate(OrderScope scope, decimal hourlyRate, string currency)
    {
        db.Record(scope.Actor, scope.Factory, "LaborRate", scope.Factory, "SET");
        db.Add(new LaborRate { FactoryId = scope.Factory, ActorId = scope.Actor, HourlyRate = hourlyRate, Currency = currency });
        await db.SaveChangesAsync();
    }

    public async Task RecordMovement(OrderScope scope, Guid id, string action, string reason)
    {
        var access = await Authorize(scope);
        var order = db.Set<WorkOrder>().Local.Single(o => o.Id == id && o.FactoryId == scope.Factory);
        if (order.Status != OrderStatus.IN_PROGRESS &&
            !(action == "RETURN" && access.Supervisor && order.Status == OrderStatus.COMPLETED))
            throw new ConflictException();
        if (!access.Supervisor && order.TechnicianId != scope.Actor) throw new AccessDeniedException();
        await Save(scope, access, order, action, order.Status, reason: reason);
    }

    public async Task<LaborSnapshot[]> ConfirmedLabor(OrderScope scope, Guid id)
    {
        var order = await Inspect(scope, id, false);
        if (!order.Supervisor) throw new AccessDeniedException();
        if (order.Status is not ("COMPLETED" or "CLOSED")) return [];
        return await db.Set<WorkInterval>().Where(t => t.WorkOrderId == id && t.Kind == "labor")
            .OrderBy(t => t.Start).Select(t => new LaborSnapshot(t.Id, t.ActorId, t.Start, t.End,
                t.Rate == null ? null : t.Rate.HourlyRate, t.Rate == null ? null : t.Rate.Currency)).ToArrayAsync();
    }
}
