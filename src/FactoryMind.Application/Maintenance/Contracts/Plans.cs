using System.Text.Json.Serialization;
using FactoryMind.Application.WorkOrders.Contracts;

namespace FactoryMind.Application.Maintenance.Contracts;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PlanInput(Guid AssetId, string Title, DateOnly Start, string Frequency, int Interval,
    string TimeZone, int DueDays, string[] Checklist, bool Active, Guid? Version = null);
public sealed record PlanInfo(Guid Id, string Asset, PlanInput Settings, DateOnly Next, int Attempts, bool Failed);
public sealed record Revision(string Actor, DateTimeOffset At, PlanInput Settings);
public sealed record CalendarEntry(Guid PlanId, string Title, string Asset, DateOnly Day, string TimeZone,
    DateTimeOffset DueAt, Guid? OrderId, string Status, string Indicator);
public sealed record MaintenanceMonth(PlanInfo[] Plans, CalendarEntry[] Entries);
public interface IPlans
{
    Task<PlanInfo> Save(OrderScope scope, Guid? id, PlanInput input);
    Task<Revision[]> History(OrderScope scope, Guid id);
    Task<MaintenanceMonth> Month(OrderScope scope, DateOnly month, Guid? assetId);
}

public interface IGeneration
{
    Task<bool> RunNext(CancellationToken cancellation);
}

// Task 43 integration contract only. No dispatch or recipient selection here.
public sealed record MaintenanceDeadlineV1(Guid FactoryId, Guid AssetId, Guid PlanId, DateOnly ScheduledDay,
    Guid OrderId, DateTimeOffset DueAt, string TimeZone);
