namespace FactoryMind.Application.Knowledge.Contracts;

public record EmbeddingProfile(string Model, string Version, int Dimensions)
{
    public string Key => FormattableString.Invariant($"{Model}:{Version}:{Dimensions}:chunks-v1");
}

public interface IEmbeddingClient
{
    EmbeddingProfile Profile { get; }
    ValueTask<float[]> Embed(string text, CancellationToken token);
}

public record IngestionStatus(Guid VersionId, string State, int Attempts);
public record SimilarityQuery(Guid AssetId, string Text, int TopK = 5);
public record Match(Guid VersionId, int Ordinal, int Page, string Text, double Distance)
{
    public string ChunkId => $"{VersionId:D}/{Ordinal}";
}

public interface IIngestion
{
    Task<bool> RunNext(CancellationToken token);
    Task Enqueue(Guid version);
    Task<IngestionStatus[]> Status(LibraryScope scope, CancellationToken token);
    Task Retry(LibraryScope scope, Guid version, CancellationToken token);
    Task<Match[]> Search(LibraryScope scope, SimilarityQuery input, CancellationToken token);
}
