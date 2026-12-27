using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using FactoryMind.Application.Knowledge.Contracts;
using Microsoft.Extensions.Configuration;

namespace FactoryMind.Infrastructure.Knowledge;

internal sealed class OfflineEmbeddings : IEmbeddingClient
{
    public EmbeddingProfile Profile { get; }

    public OfflineEmbeddings(IConfiguration configuration)
    {
        var model = configuration["Embedding:Model"] ?? "offline-token";
        var version = configuration["Embedding:Version"] ?? "1";
        if (!Regex.IsMatch(model, @"\A[A-Za-z0-9_.-]{1,64}\z") ||
            !Regex.IsMatch(version, @"\A[A-Za-z0-9_.-]{1,32}\z") ||
            !int.TryParse(configuration["Embedding:Dimensions"] ?? "256", out var dimensions) ||
            dimensions is < 32 or > 2000)
            throw new InvalidOperationException("Invalid offline embedding configuration.");
        Profile = new(model, version, dimensions);
    }

    // A repeatable token histogram for offline fixtures. No network or learned model.
    public ValueTask<float[]> Embed(string text, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var values = new float[Profile.Dimensions];
        foreach (System.Text.RegularExpressions.Match word in Regex.Matches(text.ToLowerInvariant(), @"[\p{L}\p{N}]+"))
        {
            var digest = SHA256.HashData(Encoding.UTF8.GetBytes(Profile.Key + "/" + word.Value));
            values[BinaryPrimitives.ReadUInt32LittleEndian(digest) % values.Length]++;
        }
        if (!values.Any(v => v > 0)) values[0] = 1;
        return ValueTask.FromResult(values);
    }
}
