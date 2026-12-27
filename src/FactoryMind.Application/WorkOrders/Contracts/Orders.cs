using System.Text.Json.Serialization;
using FactoryMind.Application.Administration;

namespace FactoryMind.Application.WorkOrders.Contracts;

public sealed record OrderScope(Guid Actor, Guid Factory);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record NewOrder(Guid AssetId, string Title, string Description, string Priority, string DueAt,
    Guid? IncidentId = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record Approval(Guid Version);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AssignOrder(Guid Version, Guid TechnicianId, string? Reason = null);

public sealed record Technician(Guid Id, string Username);
public sealed record OrderInfo(Guid Id, string Code, Guid FactoryId, Guid AssetId, string AssetCode, string AssetName,
    Guid? IncidentId, string? IncidentCode, string Title, string Description, string Priority, DateTimeOffset DueAt,
    string Status, Guid? TechnicianId, string? Technician, Guid Version, DateTimeOffset CreatedAt,
    ScheduledSource? Schedule = null);
public sealed record OrderEvent(string Action, Guid ActorId, string Actor, DateTimeOffset At, string? From,
    string To, Guid? PreviousId, string? Previous, Guid? TechnicianId, string? Technician, string? Reason);
public sealed record OrderDetails(OrderInfo Order, OrderEvent[] History, ExecutionInfo Execution);
public sealed record CheckInfo(Guid Id, string Label, bool Required, bool Done);
public sealed record IntervalInfo(Guid Id, string Kind, DateTimeOffset Start, DateTimeOffset End, Guid ActorId);
public sealed record TimeTotals(double LaborSeconds, double DowntimeSeconds);
public sealed record ExecutionInfo(int Progress, string? Summary, string? Outcome, string? RootCause,
    CheckInfo[] Checklist, IntervalInfo[] Intervals, TimeTotals Confirmed, TimeTotals? AssetConfirmed, bool CanReview);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkCommand(Guid Version, string? Reason = null, string? Label = null, bool? Required = null,
    Guid? ItemId = null, bool? Done = null, int? Progress = null, string? Note = null, string? Start = null,
    string? End = null, string? Summary = null, string? Outcome = null, string? RootCause = null);

public interface IWorkOrders
{
    Task<(OrderInfo Order, bool Created)> Create(OrderScope scope, string key, NewOrder input, bool aiConfirmed = false);
    Task<Page<OrderInfo>> List(OrderScope scope, bool mine, int page, int size);
    Task<OrderDetails> Get(OrderScope scope, Guid id);
    Task<Technician[]> Technicians(OrderScope scope);
    Task Approve(OrderScope scope, Guid id, Approval input, string key);
    Task Assign(OrderScope scope, Guid id, AssignOrder input, string key);
    Task Execute(OrderScope scope, Guid id, string action, WorkCommand input, string key);
}
