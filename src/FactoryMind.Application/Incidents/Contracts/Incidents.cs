using System.Text.Json.Serialization;
using FactoryMind.Application.Administration;

namespace FactoryMind.Application.Incidents.Contracts;

public sealed record IncidentScope(Guid Actor, Guid Factory);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReportInput(Guid AssetId, string Description, string DetectedAt, bool? ProductionStopped);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TriageInput(Guid Version, string Category, string Priority, string Notes, string SlaTarget);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DispositionInput(Guid Version, string Outcome, string Reason, string? OriginalCode = null);

public sealed record IncidentSummary(Guid Id, string Code, Guid AssetId, string AssetCode, string AssetName,
    string Location, string Description, DateTimeOffset DetectedAt, bool ProductionStopped,
    Guid ReporterId, string Reporter, DateTimeOffset ReportedAt, string Status, string? Priority);
public sealed record IncidentEvent(Guid ActorId, string Actor, DateTimeOffset At, string Action,
    string? From, string To, string Reason);
public sealed record IncidentDetails(IncidentSummary Report, Guid Version, string? Category, string? Notes,
    DateTimeOffset? SlaTarget, string? OriginalCode, Guid[] Photos, IncidentEvent[] History);

public interface IIncidents
{
    Task<Page<IncidentSummary>> List(IncidentScope scope, string? q, string? status, int page, int size);
    Task<IncidentDetails> Get(IncidentScope scope, Guid id);
    Task<IncidentSummary> Report(IncidentScope scope, ReportInput input);
    Task Triage(IncidentScope scope, Guid id, TriageInput input);
    Task Decide(IncidentScope scope, Guid id, DispositionInput input);
    Task<Guid> Upload(IncidentScope scope, Guid id, string? mediaType, Stream data, CancellationToken cancellation);
    Task<byte[]> Download(IncidentScope scope, Guid id, Guid photoId);
}
