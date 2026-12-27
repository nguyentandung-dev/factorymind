using FactoryMind.Infrastructure.Assets;
using FactoryMind.Infrastructure.Knowledge;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FactoryMind.Infrastructure.Copilot;

internal sealed class ChatSession
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid FactoryId { get; init; }
    public Guid OwnerId { get; init; }
    public Guid AssetId { get; init; }
    public Asset Asset { get; init; } = null!;
    public DateTimeOffset Created { get; init; } = DateTimeOffset.UtcNow;

    public static void Configure(ModelBuilder model)
    {
        var session = model.Entity<ChatSession>();
        session.HasIndex(s => new { s.FactoryId, s.OwnerId, s.Created });
        session.HasOne<IdentityUser<Guid>>().WithMany().HasForeignKey(s => s.OwnerId).OnDelete(DeleteBehavior.Restrict);
        session.HasOne(s => s.Asset).WithMany().HasForeignKey(s => new { s.FactoryId, s.AssetId })
            .HasPrincipalKey(a => new { a.FactoryId, a.Id }).OnDelete(DeleteBehavior.Restrict);

        var message = model.Entity<ChatMessage>();
        message.HasIndex(m => new { m.SessionId, m.At });
        message.HasOne<ChatSession>().WithMany().HasForeignKey(m => m.SessionId);
        message.Property(m => m.Question).HasMaxLength(1000);
        var source = model.Entity<ChatSource>();
        source.HasKey(s => new { s.MessageId, s.VersionId, s.Ordinal });
        source.HasOne<ChatMessage>().WithMany(m => m.Sources).HasForeignKey(s => s.MessageId);
        source.HasOne<DocumentChunk>().WithMany().HasForeignKey(s => new { s.VersionId, s.Ordinal })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

// One atomic turn. Answer text is resolved from live citations and never copied into chat history.
internal sealed class ChatMessage
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid SessionId { get; init; }
    public required string Question { get; init; }
    public required string Mode { get; init; }
    public string? PromptVersion { get; init; }
    public required string Pipeline { get; init; }
    public DateTimeOffset At { get; init; } = DateTimeOffset.UtcNow;
    public List<ChatSource> Sources { get; } = [];
}

internal record ChatSource(Guid MessageId, Guid VersionId, int Ordinal);
