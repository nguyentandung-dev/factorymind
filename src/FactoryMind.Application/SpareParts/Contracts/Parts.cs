using System.Text.Json.Serialization;
using FactoryMind.Application.WorkOrders.Contracts;

namespace FactoryMind.Application.SpareParts.Contracts;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PartInput(string Code, string Name, string Unit, [property: JsonRequired] decimal Minimum,
    [property: JsonRequired] decimal UnitCost,
    string Currency, Guid[] ModelIds, Guid? Version = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RateInput([property: JsonRequired] decimal HourlyRate, string Currency);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MovementInput(string Kind, decimal Quantity, string Reason, Guid? OrderId = null,
    Guid? IssueId = null, Guid? Version = null);

public sealed record PartInfo(Guid Id, string Code, string Name, string Unit, decimal OnHand, decimal Minimum,
    decimal UnitCost, string Currency, Guid[] ModelIds, Guid Version);
public sealed record StockCatalog(PartInfo[] Parts, RateInfo[] Rates);
public sealed record MovementInfo(Guid Id, Guid PartId, string Code, string Unit, string Kind, decimal Delta,
    decimal? Balance, decimal? UnitCost, string? Currency, Guid? OrderId, Guid? IssueId, Guid ActorId,
    DateTimeOffset At, string Reason, decimal? Returnable)
{
    [JsonNumberHandling(JsonNumberHandling.WriteAsString | JsonNumberHandling.AllowReadingFromString)]
    public decimal? NetCost => OrderId.HasValue ? -Delta * UnitCost : null;
}
public sealed record AvailablePart(Guid Id, string Code, string Name, string Unit, decimal OnHand);
[JsonNumberHandling(JsonNumberHandling.WriteAsString | JsonNumberHandling.AllowReadingFromString)]
public sealed record LaborLine(LaborSnapshot Entry, decimal? Amount);
[JsonNumberHandling(JsonNumberHandling.WriteAsString | JsonNumberHandling.AllowReadingFromString)]
public sealed record CostTotal(string Currency, decimal Labor, decimal Parts, decimal Total);
public sealed record CostReport(LaborLine[] Labor, CostTotal[] Totals, int UnpricedIntervals, bool Final);
public sealed record OrderMaterials(Guid Version, AvailablePart[] Available, MovementInfo[] Movements, CostReport? Costs);

public interface IParts
{
    Task<StockCatalog> Catalog(OrderScope scope);
    Task<PartInfo> Save(OrderScope scope, Guid? partId, PartInput input);
    Task SetRate(OrderScope scope, RateInput input);
    Task<MovementInfo[]> Ledger(OrderScope scope, Guid partId);
    Task<Guid> Move(OrderScope scope, Guid partId, MovementInput input, string key);
    Task<OrderMaterials> Materials(OrderScope scope, Guid orderId);
}
