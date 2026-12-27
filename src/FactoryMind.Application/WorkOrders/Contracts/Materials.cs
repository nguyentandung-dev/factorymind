namespace FactoryMind.Application.WorkOrders.Contracts;

public sealed record MaterialsOrder(Guid AssetId, string Status, Guid Version, bool Supervisor);
public sealed record RateInfo(long Id, Guid ActorId, DateTimeOffset At, decimal HourlyRate, string Currency);
public sealed record LaborSnapshot(Guid IntervalId, Guid TechnicianId, DateTimeOffset Start, DateTimeOffset End,
    decimal? HourlyRate, string? Currency);

public interface IMaterialsOrders
{
    Task<MaterialsOrder> Inspect(OrderScope scope, Guid id, bool forUpdate);
    Task RecordMovement(OrderScope scope, Guid id, string action, string reason);
    Task<LaborSnapshot[]> ConfirmedLabor(OrderScope scope, Guid id);
    Task<RateInfo[]> Rates(Guid factoryId);
    Task SetRate(OrderScope scope, decimal hourlyRate, string currency);
}
