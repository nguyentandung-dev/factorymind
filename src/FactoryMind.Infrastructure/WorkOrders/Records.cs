using FactoryMind.Domain.WorkOrders;
using FactoryMind.Infrastructure.Assets;
using FactoryMind.Infrastructure.Incidents;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FactoryMind.Infrastructure.WorkOrders;

internal sealed class WorkOrder
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Code { get; init; } = "WO-" + Guid.NewGuid().ToString("N").ToUpperInvariant();
    public Guid FactoryId { get; init; }
    public Guid CreatorId { get; init; }
    public required string RequestKey { get; init; }
    public required string RequestPayload { get; init; }
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
    public Guid AssetId { get; init; }
    public required string AssetCode { get; init; }
    public required string AssetName { get; init; }
    public Guid? IncidentId { get; init; }
    public string? IncidentCode { get; set; }
    public required string Title { get; init; }
    public required string Description { get; init; }
    public required string Priority { get; init; }
    public DateTimeOffset DueAt { get; init; }
    public OrderStatus Status { get; set; } = OrderStatus.DRAFT;
    public Guid? TechnicianId { get; set; }
    public string? Technician { get; set; }
    public Guid Version { get; set; } = Guid.NewGuid();
    public int Progress { get; set; }
    public string? Summary { get; set; }
    public string? Outcome { get; set; }
    public string? RootCause { get; set; }
}

internal sealed class WorkOrderHistory
{
    public long Id { get; init; }
    public Guid WorkOrderId { get; init; }
    public required string Action { get; init; }
    public Guid ActorId { get; init; }
    public required string Actor { get; init; }
    public DateTimeOffset At { get; init; } = DateTimeOffset.UtcNow;
    public string? From { get; init; }
    public required string To { get; init; }
    public Guid? PreviousId { get; init; }
    public string? Previous { get; init; }
    public Guid? TechnicianId { get; init; }
    public string? Technician { get; init; }
    public string? Reason { get; init; }
}

internal static class WorkOrderMapping
{
    internal static void Configure(ModelBuilder builder)
    {
        var order = builder.Entity<WorkOrder>();
        order.HasIndex(o => o.Code).IsUnique();
        order.HasIndex(o => new { o.FactoryId, o.CreatorId, o.RequestKey }).IsUnique();
        order.HasIndex(o => new { o.FactoryId, o.TechnicianId, o.DueAt });
        order.Property(o => o.Status).HasConversion<string>();
        order.Property(o => o.Version).IsConcurrencyToken();
        order.HasOne<Asset>().WithMany().HasForeignKey(o => new { o.FactoryId, o.AssetId })
            .HasPrincipalKey(a => new { a.FactoryId, a.Id }).OnDelete(DeleteBehavior.Restrict);
        order.HasOne<Incident>().WithMany().HasForeignKey(o => new { o.FactoryId, o.AssetId, o.IncidentId })
            .HasPrincipalKey(i => new { i.FactoryId, i.AssetId, i.Id }).OnDelete(DeleteBehavior.Restrict);
        order.HasOne<IdentityUser<Guid>>().WithMany().HasForeignKey(o => o.CreatorId).OnDelete(DeleteBehavior.Restrict);
        order.HasOne<IdentityUser<Guid>>().WithMany().HasForeignKey(o => o.TechnicianId).OnDelete(DeleteBehavior.Restrict);
        order.ToTable(t => t.HasCheckConstraint("CK_WorkOrder_Assignment",
            """("Status" NOT IN ('DRAFT','APPROVED')) = ("TechnicianId" IS NOT NULL)"""));
        ExecutionMapping.Configure(builder);
        var history = builder.Entity<WorkOrderHistory>();
        history.HasIndex(h => new { h.WorkOrderId, h.Id });
        history.HasOne<WorkOrder>().WithMany().HasForeignKey(h => h.WorkOrderId).OnDelete(DeleteBehavior.Restrict);
        history.HasOne<IdentityUser<Guid>>().WithMany().HasForeignKey(h => h.ActorId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<IncidentHistory>().HasOne<WorkOrder>().WithMany()
            .HasForeignKey(h => h.WorkOrderId).OnDelete(DeleteBehavior.Restrict);
    }
}
