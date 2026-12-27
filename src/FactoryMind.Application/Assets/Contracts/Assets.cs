using System.Text.Json.Serialization;
using FactoryMind.Application.Administration;

namespace FactoryMind.Application.Assets.Contracts;

public sealed record AssetScope(Guid Actor, Guid Factory);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CatalogInput(string Code, string Name, bool Active, Guid? TypeId = null, Guid? ManufacturerId = null);
public sealed record CatalogItem(Guid Id, string Kind, string Code, string Name, bool Active, Guid? TypeId, Guid? ManufacturerId);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AssetInput(string Code, string Name, Guid ModelId, Guid AreaId, Guid LineId,
    string Serial, string Criticality, Dictionary<string, string>? Metadata, string? Reason = null, Guid? Version = null);

public sealed record AssetInfo(Guid Id, Guid FactoryId, string Code, string Name, Guid ModelId, string Model,
    string Manufacturer, string Type, Guid AreaId, string Area, Guid LineId, string Line, string Serial,
    string Criticality, Dictionary<string, string> Metadata, string Status, Guid Version);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ChangeStatus(string Status, string Reason, Guid Version);
public sealed record AssetEvent(Guid ActorId, string Actor, DateTimeOffset At, string? From, string To, string Reason,
    Guid? FromLineId, Guid ToLineId, string? FromLocation, string ToLocation);
public sealed record AssetSearch(string? Q, string? Status, Guid? LineId, Guid? TypeId, int Page = 1, int Size = 20);

public interface IAssets
{
    Task<CatalogItem[]> Catalog(AssetScope scope);
    Task<Guid> SaveCatalog(AssetScope scope, string kind, Guid? id, CatalogInput input);
    Task DeleteCatalog(AssetScope scope, string kind, Guid id);
    Task<Page<AssetInfo>> List(AssetScope scope, AssetSearch search);
    Task<AssetInfo> Get(AssetScope scope, Guid id);
    Task<Guid> Save(AssetScope scope, Guid? id, AssetInput input);
    Task Change(AssetScope scope, Guid id, ChangeStatus input);
    Task<AssetEvent[]> History(AssetScope scope, Guid id);
    Task RecordMaintenance(AssetScope scope, Guid id, string reference);
}
