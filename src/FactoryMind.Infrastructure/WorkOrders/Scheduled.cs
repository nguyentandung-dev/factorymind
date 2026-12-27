using System.Text.Json;
using FactoryMind.Application.Administration;
using FactoryMind.Application.Assets.Contracts;
using FactoryMind.Application.WorkOrders.Contracts;
using Microsoft.EntityFrameworkCore;

namespace FactoryMind.Infrastructure.WorkOrders;

internal sealed partial class OrderDirectory : IScheduledOrders
{
    private const string ScheduledPrefix = "pm/";
    private static ScheduledSource? Source(WorkOrder order) =>
        order.RequestKey.StartsWith(ScheduledPrefix, StringComparison.Ordinal)
            ? JsonSerializer.Deserialize<ScheduledSource>(order.RequestPayload) : null;

    public async Task<string> Supervisor(OrderScope scope) => (await Authorize(scope, true)).Username;

    public async Task<Dictionary<Guid, string>> Statuses(Guid factory, Guid[] ids) =>
        await db.Set<WorkOrder>().Where(o => o.FactoryId == factory && ids.Contains(o.Id))
            .ToDictionaryAsync(o => o.Id, o => o.Status.ToString());

    public async Task<Guid> Stage(OrderScope owner, ScheduledDraft draft, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        await Supervisor(owner);
        var asset = await assets.Get(new AssetScope(owner.Actor, owner.Factory), draft.AssetId);
        if (asset.Status == "Retired") throw new ConflictException();
        var order = new WorkOrder
        {
            FactoryId = owner.Factory, CreatorId = owner.Actor, AssetId = asset.Id, AssetCode = asset.Code,
            AssetName = asset.Name, Title = draft.Title, Priority = "Medium", DueAt = draft.DueAt,
            CreatedAt = draft.CreatedAt, Description = $"Preventive plan {draft.PlanId} · {draft.Day:yyyy-MM-dd}",
            // Slash is outside the public corrective request-key alphabet.
            RequestKey = $"{ScheduledPrefix}{draft.PlanId:N}/{draft.Day.DayNumber}",
            RequestPayload = JsonSerializer.Serialize(new ScheduledSource(draft.PlanId, draft.Day, draft.ScheduledAt))
        };
        db.Record(owner.Actor, owner.Factory, "WorkOrder", order.Id, "GENERATE");
        db.Add(order);
        foreach (var label in draft.Checklist)
            db.Add(new WorkCheck { WorkOrderId = order.Id, Label = label, Required = true });
        db.Add(new WorkOrderHistory
        {
            WorkOrderId = order.Id, Action = "GENERATE", ActorId = owner.Actor,
            Actor = "Maintenance worker (on behalf of plan owner)", At = draft.CreatedAt,
            To = "DRAFT", Reason = order.Description
        });
        return order.Id;
    }
}
