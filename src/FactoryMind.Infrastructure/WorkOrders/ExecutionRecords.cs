using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FactoryMind.Infrastructure.WorkOrders;

internal sealed class WorkCheck
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid WorkOrderId { get; init; }
    public required string Label { get; init; }
    public bool Required { get; init; }
    public bool Done { get; set; }
}

internal sealed class WorkInterval
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid WorkOrderId { get; init; }
    public Guid ActorId { get; init; }
    public required string Kind { get; init; }
    public DateTimeOffset Start { get; init; }
    public DateTimeOffset End { get; init; }
}

internal sealed class OrderReceipt
{
    public Guid WorkOrderId { get; init; }
    public Guid ActorId { get; init; }
    public required string Key { get; init; }
    public required string Fingerprint { get; init; }
}

internal static class ExecutionMapping
{
    public static void Configure(ModelBuilder builder)
    {
        var checks = builder.Entity<WorkCheck>();
        checks.HasOne<WorkOrder>().WithMany().HasForeignKey(c => c.WorkOrderId).OnDelete(DeleteBehavior.Restrict);
        checks.HasIndex(c => new { c.WorkOrderId, c.Label }).IsUnique();
        var times = builder.Entity<WorkInterval>();
        times.HasOne<WorkOrder>().WithMany().HasForeignKey(t => t.WorkOrderId).OnDelete(DeleteBehavior.Restrict);
        times.HasOne<IdentityUser<Guid>>().WithMany().HasForeignKey(t => t.ActorId).OnDelete(DeleteBehavior.Restrict);
        times.HasIndex(t => new { t.ActorId, t.Kind, t.Start });
        times.ToTable(t => t.HasCheckConstraint("CK_WorkInterval_Duration",
            """ "Kind" IN ('labor','downtime') AND "End" > "Start" AND "End" - "Start" <= interval '24 hours' """));
        var receipt = builder.Entity<OrderReceipt>();
        receipt.HasKey(r => new { r.WorkOrderId, r.ActorId, r.Key });
        receipt.HasOne<WorkOrder>().WithMany().HasForeignKey(r => r.WorkOrderId).OnDelete(DeleteBehavior.Restrict);
        receipt.HasOne<IdentityUser<Guid>>().WithMany().HasForeignKey(r => r.ActorId).OnDelete(DeleteBehavior.Restrict);
    }
}
