using FactoryMind.Application.Knowledge.Contracts;

namespace FactoryMind.Application.Copilot;

public sealed record Evidence(string ChunkId, string Text);
public sealed record InferenceRequest(string Question, Evidence[] UntrustedEvidence,
    string PromptVersion = PromptVersions.Evidence);
public sealed record InferenceResult(string[] ChunkIds);
public sealed class InferenceUnavailableException : Exception;

public interface ILLMClient
{
    string Mode { get; }
    Task<InferenceResult> GenerateAsync(InferenceRequest request, CancellationToken token);
}

public record StartChat(Guid AssetId);
public record AskChat(string Question);
public record SessionInfo(Guid Id, Guid AssetId, string Asset, DateTimeOffset Created);
public record ChatIndex(string Mode, SessionInfo[] Sessions);
public record Citation(string ChunkId, Guid VersionId, string Title, int Version, int Page, string Quote);
public record Message(Guid Id, string Question, DateTimeOffset At, string Mode, string State, Citation[] Citations);
public record CitedFile(byte[] Bytes, int Page);

public interface IChat
{
    Task<ChatIndex> List(LibraryScope scope, CancellationToken token);
    Task<SessionInfo> Start(LibraryScope scope, StartChat input, CancellationToken token);
    Task<Message[]> History(LibraryScope scope, Guid session, CancellationToken token);
    Task<Message> Ask(LibraryScope scope, Guid session, AskChat input, CancellationToken token);
    Task<CitedFile> Open(LibraryScope scope, Guid session, Guid message, Guid version, int ordinal, CancellationToken token);
}
