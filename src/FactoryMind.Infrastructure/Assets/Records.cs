using FactoryMind.Domain.Assets;
using FactoryMind.Infrastructure.Identity;
using FactoryMind.Infrastructure.Organization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FactoryMind.Infrastructure.Assets;

internal sealed class CatalogEntry
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid FactoryId { get; init; }
    public required string Kind { get; init; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public bool Active { get; set; }
    public Guid? ManufacturerId { get; init; }
    public CatalogEntry? Manufacturer { get; init; }
    public Guid? TypeId { get; init; }
    public CatalogEntry? Type { get; init; }
}

internal sealed class Asset
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid FactoryId { get; init; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Serial { get; set; } = "";
    public string Criticality { get; set; } = "";
    public string Metadata { get; set; } = "{}";
    public Guid ModelId { get; set; }
    public CatalogEntry Model { get; init; } = null!;
    public Guid LineId { get; set; }
    public ProductionLine Line { get; init; } = null!;
    public EquipmentStatus Status { get; set; }
    public Guid Version { get; set; } = Guid.NewGuid();
}

internal sealed class AssetEventRecord
{
    public long Id { get; init; }
    public Guid AssetId { get; init; }
    public Guid ActorId { get; init; }
    public required string Actor { get; init; }
    public DateTimeOffset At { get; init; } = DateTimeOffset.UtcNow;
    public EquipmentStatus? From { get; init; }
    public EquipmentStatus To { get; init; }
    public required string Reason { get; init; }
    public Guid? FromLineId { get; init; }
    public Guid ToLineId { get; init; }
    public string? FromLocation { get; init; }
    public required string ToLocation { get; init; }
}

internal static class AssetMapping
{
    internal static void Configure(ModelBuilder builder)
    {
        var catalog = builder.Entity<CatalogEntry>();
        catalog.HasOne<Factory>().WithMany().HasForeignKey(c => c.FactoryId).OnDelete(DeleteBehavior.Restrict);
        catalog.HasIndex(c => new { c.FactoryId, c.Kind, c.Code }).IsUnique();
        catalog.HasOne(c => c.Type).WithMany().HasForeignKey(c => new { c.FactoryId, c.TypeId })
            .HasPrincipalKey(c => new { c.FactoryId, c.Id }).OnDelete(DeleteBehavior.Restrict);
        catalog.HasOne(c => c.Manufacturer).WithMany().HasForeignKey(c => new { c.FactoryId, c.ManufacturerId })
            .HasPrincipalKey(c => new { c.FactoryId, c.Id }).OnDelete(DeleteBehavior.Restrict);

        var asset = builder.Entity<Asset>();
        asset.HasIndex(a => new { a.FactoryId, a.Code }).IsUnique();
        asset.HasOne(a => a.Model).WithMany().HasForeignKey(a => new { a.FactoryId, a.ModelId })
            .HasPrincipalKey(c => new { c.FactoryId, c.Id }).OnDelete(DeleteBehavior.Restrict);
        asset.HasOne(a => a.Line).WithMany().HasForeignKey(a => a.LineId).OnDelete(DeleteBehavior.Restrict);
        asset.Property(a => a.Metadata).HasColumnType("jsonb");
        asset.Property(a => a.Status).HasConversion<string>();
        asset.Property(a => a.Version).IsConcurrencyToken();

        var history = builder.Entity<AssetEventRecord>();
        history.HasOne<Asset>().WithMany().HasForeignKey(e => e.AssetId).OnDelete(DeleteBehavior.Restrict);
        history.HasOne<IdentityUser<Guid>>().WithMany().HasForeignKey(e => e.ActorId).OnDelete(DeleteBehavior.Restrict);
        history.HasIndex(e => new { e.AssetId, e.Id });
        history.Property(e => e.From).HasConversion<string>();
        history.Property(e => e.To).HasConversion<string>();
    }
}
