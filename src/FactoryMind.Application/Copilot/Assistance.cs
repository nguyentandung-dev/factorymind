using System.Text.Json.Serialization;
using FactoryMind.Application.Incidents.Contracts;

namespace FactoryMind.Application.Copilot;

public record ClassificationInput(string Description, bool ProductionStopped, string PromptVersion);
public record Classification(string Category, string Priority, string Evidence);
public interface IClassificationProvider
{
    Task<string?> Generate(ClassificationInput input, CancellationToken token);
}

public record SuggestionInfo(Guid Id, Guid Version, string Category, string Priority, string Evidence,
    string PromptVersion, Guid GeneratedBy, DateTimeOffset GeneratedAt, string Decision, Guid? ReviewedBy,
    DateTimeOffset? ReviewedAt, string? Reason, string? FinalCategory, string? FinalPriority);
public record HandoverInfo(Guid Id, string Title, string Body, string SourceCode, Guid Version, string PromptVersion,
    Guid ConfirmedBy, DateTimeOffset ConfirmedAt);
public record AssistanceInfo(SuggestionInfo[] Suggestions, HandoverInfo[] Handovers);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public record ReviewSuggestion(Guid Version, string Decision, string Reason,
    string? Category = null, string? Priority = null, string? SlaTarget = null);
public record BusinessDraft(string Kind, string Title, string Body, string Priority, Guid SourceId,
    string SourceCode, Guid Version, string PromptVersion);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public record ConfirmDraft(Guid Version, string PromptVersion, bool Confirmed, string? DueAt = null);

public interface IIncidentAssistance
{
    Task<AssistanceInfo> History(IncidentScope scope, Guid incident, CancellationToken token);
    Task<Guid?> Suggest(IncidentScope scope, Guid incident, CancellationToken token);
    Task Review(IncidentScope scope, Guid incident, Guid suggestion, ReviewSuggestion review, CancellationToken token);
    Task<BusinessDraft> Preview(IncidentScope scope, Guid incident, string kind, CancellationToken token);
    Task<Guid> Confirm(IncidentScope scope, Guid incident, string kind, ConfirmDraft input, CancellationToken token);
}
