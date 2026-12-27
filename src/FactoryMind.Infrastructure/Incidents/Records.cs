using FactoryMind.Domain.Incidents;
using FactoryMind.Infrastructure.Assets;
using FactoryMind.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FactoryMind.Infrastructure.Incidents;

internal sealed class Incident
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Code { get; init; } = "INC-" + Guid.NewGuid().ToString("N").ToUpperInvariant();
    public Guid FactoryId { get; init; }
    public Guid AssetId { get; init; }
    public required string AssetCode { get; init; }
    public required string AssetName { get; init; }
    public required string Location { get; init; }
    public required string Description { get; init; }
    public DateTimeOffset DetectedAt { get; init; }
    public bool ProductionStopped { get; init; }
    public Guid ReporterId { get; init; }
    public required string Reporter { get; init; }
    public DateTimeOffset ReportedAt { get; init; } = DateTimeOffset.UtcNow;
    public IncidentStatus Status { get; set; } = IncidentStatus.REPORTED;
    public string? Category { get; set; }
    public string? Priority { get; set; }
    public string? Notes { get; set; }
    public DateTimeOffset? SlaTarget { get; set; }
    public Guid? OriginalId { get; set; }
    public Guid Version { get; set; } = Guid.NewGuid();
}

internal sealed class IncidentHistory
{
    public Guid? WorkOrderId { get; init; }
    public string? WorkOrderCode { get; init; }
    public long Id { get; init; }
    public Guid IncidentId { get; init; }
    public Guid ActorId { get; init; }
    public required string Actor { get; init; }
    public DateTimeOffset At { get; init; } = DateTimeOffset.UtcNow;
    public required string Action { get; init; }
    public string? From { get; init; }
    public required string To { get; init; }
    public required string Reason { get; init; }
}

internal sealed class IncidentPhoto
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid IncidentId { get; init; }
    public required byte[] Bytes { get; init; }
}

internal static class IncidentMapping
{
    internal static void Configure(ModelBuilder builder)
    {
        var incident = builder.Entity<Incident>();
        incident.HasIndex(i => i.Code).IsUnique();
        incident.HasIndex(i => new { i.FactoryId, i.ReportedAt });
        incident.HasIndex(i => new { i.FactoryId, i.ReporterId, i.ReportedAt });
        incident.Property(i => i.Status).HasConversion<string>();
        incident.Property(i => i.Version).IsConcurrencyToken();
        incident.HasOne<Factory>().WithMany().HasForeignKey(i => i.FactoryId).OnDelete(DeleteBehavior.Restrict);
        incident.HasOne<Asset>().WithMany().HasForeignKey(i => i.AssetId).OnDelete(DeleteBehavior.Restrict);
        incident.HasOne<IdentityUser<Guid>>().WithMany().HasForeignKey(i => i.ReporterId).OnDelete(DeleteBehavior.Restrict);
        incident.HasOne<Incident>().WithMany().HasForeignKey(i => new { i.FactoryId, i.AssetId, i.OriginalId })
            .HasPrincipalKey(i => new { i.FactoryId, i.AssetId, i.Id }).OnDelete(DeleteBehavior.Restrict);
        incident.ToTable(t => t.HasCheckConstraint("CK_Incident_Original",
            """("Status" = 'DUPLICATE') = ("OriginalId" IS NOT NULL) AND "OriginalId" IS DISTINCT FROM "Id" """));
        var history = builder.Entity<IncidentHistory>();
        history.HasIndex(h => new { h.IncidentId, h.Id });
        history.HasOne<Incident>().WithMany().HasForeignKey(h => h.IncidentId).OnDelete(DeleteBehavior.Restrict);
        history.HasOne<IdentityUser<Guid>>().WithMany().HasForeignKey(h => h.ActorId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<IncidentPhoto>().HasOne<Incident>().WithMany()
            .HasForeignKey(p => p.IncidentId).OnDelete(DeleteBehavior.Restrict);
    }
}
