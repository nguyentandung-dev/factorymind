namespace FactoryMind.Application.WorkOrders.Contracts;

public sealed record ScheduledDraft(Guid PlanId, DateOnly Day, Guid AssetId, string Title, string[] Checklist,
    DateTimeOffset ScheduledAt, DateTimeOffset DueAt, DateTimeOffset CreatedAt);
public sealed record ScheduledSource(Guid PlanId, DateOnly Day, DateTimeOffset ScheduledAt);
public interface IScheduledOrders
{
    Task<string> Supervisor(OrderScope scope);
    Task<Guid> Stage(OrderScope owner, ScheduledDraft draft, CancellationToken cancellation);
    Task<Dictionary<Guid, string>> Statuses(Guid factory, Guid[] ids);
}
