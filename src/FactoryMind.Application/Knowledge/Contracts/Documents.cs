namespace FactoryMind.Application.Knowledge.Contracts;

public record LibraryScope(Guid Actor, Guid Factory);
public record DocumentEvent(Guid Actor, DateTimeOffset At, string Action);
public record Revision(Guid Id, Guid DocumentId, int Number, string Title, Guid[] ModelIds,
    string State, int Pages, int ChunkCount, string Sha256, DocumentEvent[] History);
public record Passage(Guid VersionId, int Page, int Ordinal, string Text);

public interface IDocuments
{
    Task<Revision[]> List(LibraryScope scope);
    Task<Guid> Upload(LibraryScope scope, Guid? documentId, string title, Guid[] models, Stream source, CancellationToken token);
    Task Change(LibraryScope scope, Guid version, string action);
    Task<byte[]> Download(LibraryScope scope, Guid version);
    Task<Passage[]> Read(LibraryScope scope, Guid version, bool approvedOnly);
}

public interface IPdfParser
{
    Task<string[]> Parse(byte[] bytes, CancellationToken token);
}

public sealed class UnsupportedScanException : Exception;
