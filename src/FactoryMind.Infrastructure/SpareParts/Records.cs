using FactoryMind.Infrastructure.Assets;
using FactoryMind.Infrastructure.Identity;
using FactoryMind.Infrastructure.WorkOrders;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FactoryMind.Infrastructure.SpareParts;

internal sealed class SparePart
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid FactoryId { get; init; }
    public required string Code { get; init; }
    public required string Unit { get; init; }
    public string Name { get; set; } = "";
    public decimal Minimum { get; set; }
    public decimal OnHand { get; set; }
    public decimal UnitCost { get; set; }
    public string Currency { get; set; } = "";
    public Guid Version { get; set; } = Guid.NewGuid();
    public List<PartModel> Models { get; } = [];
}

internal sealed class PartModel
{
    public Guid FactoryId { get; init; }
    public Guid PartId { get; init; }
    public Guid ModelId { get; init; }
}

internal sealed class StockMovement
{
    public long Sequence { get; init; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid FactoryId { get; init; }
    public Guid PartId { get; init; }
    public Guid ActorId { get; init; }
    public Guid? OrderId { get; init; }
    public Guid? IssueId { get; init; }
    public required string Kind { get; init; }
    public required string Reason { get; init; }
    public decimal Delta { get; init; }
    public decimal Balance { get; init; }
    public decimal UnitCost { get; init; }
    public required string Currency { get; init; }
    public DateTimeOffset At { get; init; } = DateTimeOffset.UtcNow;
    public required string Key { get; init; }
    public required string Payload { get; init; }
}

internal static class StockMapping
{
    public static void Configure(ModelBuilder model)
    {
        var part = model.Entity<SparePart>();
        part.HasOne<Factory>().WithMany().HasForeignKey(p => p.FactoryId).OnDelete(DeleteBehavior.Restrict);
        part.HasIndex(p => new { p.FactoryId, p.Code }).IsUnique();
        part.Property(p => p.Version).IsConcurrencyToken();
        part.Property(p => p.OnHand).HasPrecision(12, 3);
        part.Property(p => p.Minimum).HasPrecision(12, 3);
        part.Property(p => p.UnitCost).HasPrecision(13, 4);
        part.ToTable(t => t.HasCheckConstraint("CK_Part_Bounds",
            """ "OnHand" >= 0 AND "Minimum" >= 0 AND "UnitCost" >= 0 AND "Code" = upper("Code") """));
        var mapping = model.Entity<PartModel>();
        mapping.HasKey(m => new { m.PartId, m.ModelId });
        mapping.HasOne<SparePart>().WithMany(p => p.Models).HasForeignKey(m => new { m.FactoryId, m.PartId })
            .HasPrincipalKey(p => new { p.FactoryId, p.Id }).OnDelete(DeleteBehavior.Restrict);
        mapping.HasOne<CatalogEntry>().WithMany().HasForeignKey(m => new { m.FactoryId, m.ModelId })
            .HasPrincipalKey(m => new { m.FactoryId, m.Id }).OnDelete(DeleteBehavior.Restrict);

        var move = model.Entity<StockMovement>();
        move.HasKey(m => m.Sequence);
        move.Property(m => m.Sequence).ValueGeneratedOnAdd();
        move.HasIndex(m => new { m.FactoryId, m.ActorId, m.Key }).IsUnique();
        move.HasIndex(m => new { m.FactoryId, m.PartId, m.Sequence });
        move.HasOne<SparePart>().WithMany().HasForeignKey(m => new { m.FactoryId, m.PartId })
            .HasPrincipalKey(p => new { p.FactoryId, p.Id }).OnDelete(DeleteBehavior.Restrict);
        move.HasOne<StockMovement>().WithMany().HasForeignKey(m => m.IssueId)
            .HasPrincipalKey(m => m.Id).OnDelete(DeleteBehavior.Restrict);
        move.HasOne<IdentityUser<Guid>>().WithMany().HasForeignKey(m => m.ActorId).OnDelete(DeleteBehavior.Restrict);
        move.HasOne<WorkOrder>().WithMany().HasForeignKey(m => m.OrderId).OnDelete(DeleteBehavior.Restrict);
        move.Property(m => m.Delta).HasPrecision(12, 3);
        move.Property(m => m.Balance).HasPrecision(12, 3);
        move.Property(m => m.UnitCost).HasPrecision(13, 4);
        move.ToTable(t => t.HasCheckConstraint("CK_Movement_Shape", """
            "Balance" >= 0 AND "UnitCost" >= 0 AND (
                ("Kind" = 'ADJUST' AND "Delta" <> 0 AND "OrderId" IS NULL AND "IssueId" IS NULL) OR
                ("Kind" = 'ISSUE' AND "Delta" < 0 AND "OrderId" IS NOT NULL AND "IssueId" IS NULL) OR
                ("Kind" = 'RETURN' AND "Delta" > 0 AND "OrderId" IS NOT NULL AND "IssueId" IS NOT NULL))
            """));
    }
}
