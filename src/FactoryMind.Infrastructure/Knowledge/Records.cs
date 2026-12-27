using FactoryMind.Infrastructure.Assets;
using FactoryMind.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;

namespace FactoryMind.Infrastructure.Knowledge;

internal sealed class DocumentVersion
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid FactoryId { get; init; }
    public Guid DocumentId { get; init; }
    public int Number { get; init; }
    public required string Title { get; init; }
    public required string Sha256 { get; init; }
    public int Pages { get; init; }
    public string State { get; set; } = "Pending";
    public List<DocumentModel> Models { get; } = [];
    public List<DocumentChunk> Chunks { get; } = [];
    public List<DocumentAudit> History { get; } = [];

    public static void Configure(ModelBuilder builder)
    {
        var version = builder.Entity<DocumentVersion>();
        version.HasOne<Factory>().WithMany().HasForeignKey(v => v.FactoryId).OnDelete(DeleteBehavior.Restrict);
        version.Property(v => v.State).IsConcurrencyToken();
        version.HasIndex(v => new { v.FactoryId, v.DocumentId, v.Number }).IsUnique();
        version.HasIndex(v => new { v.FactoryId, v.DocumentId }).IsUnique().HasFilter("\"State\" = 'Approved'");
        version.HasIndex(v => new { v.DocumentId, v.FactoryId }).IsUnique()
            .HasFilter("\"State\" IN ('Pending','Reviewed')");
        var model = builder.Entity<DocumentModel>();
        model.HasKey(m => new { m.VersionId, m.ModelId });
        model.HasOne<DocumentVersion>().WithMany(v => v.Models).HasForeignKey(m => new { m.FactoryId, m.VersionId })
            .HasPrincipalKey(v => new { v.FactoryId, v.Id });
        model.HasOne<CatalogEntry>().WithMany().HasForeignKey(m => new { m.FactoryId, m.ModelId })
            .HasPrincipalKey(c => new { c.FactoryId, c.Id }).OnDelete(DeleteBehavior.Restrict);
        var file = builder.Entity<DocumentFile>();
        file.HasKey(f => f.VersionId);
        file.HasOne<DocumentVersion>().WithOne().HasForeignKey<DocumentFile>(f => f.VersionId);
        var chunk = builder.Entity<DocumentChunk>();
        chunk.HasKey(c => new { c.VersionId, c.Ordinal });
        chunk.HasOne<DocumentVersion>().WithMany(v => v.Chunks).HasForeignKey(c => c.VersionId);
        var audit = builder.Entity<DocumentAudit>();
        audit.HasKey(a => new { a.VersionId, a.Action });
        audit.HasOne<DocumentVersion>().WithMany(v => v.History).HasForeignKey(a => a.VersionId);
    }
}

internal record DocumentFile(Guid VersionId, byte[] Bytes);
internal record DocumentModel(Guid FactoryId, Guid VersionId, Guid ModelId);
internal record DocumentChunk(Guid VersionId, int Page, int Ordinal, string Text);
internal record DocumentAudit(Guid VersionId, Guid Actor, DateTimeOffset At, string Action);
