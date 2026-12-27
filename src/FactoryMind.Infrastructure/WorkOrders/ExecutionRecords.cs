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

internal sealed class LaborRate
{
    public long Id { get; init; }
    public Guid FactoryId { get; init; }
    public Guid ActorId { get; init; }
    public DateTimeOffset At { get; init; } = DateTimeOffset.UtcNow;
    public decimal HourlyRate { get; init; }
    public required string Currency { get; init; }
}

internal sealed class WorkInterval
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid WorkOrderId { get; init; }
    public Guid ActorId { get; init; }
    public required string Kind { get; init; }
    public DateTimeOffset Start { get; init; }
    public DateTimeOffset End { get; init; }
    public long? RateId { get; init; }
    public LaborRate? Rate { get; init; }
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
        var rate = builder.Entity<LaborRate>();
        rate.HasIndex(r => new { r.FactoryId, r.Id });
        rate.Property(r => r.HourlyRate).HasPrecision(13, 4);
        rate.HasOne<Identity.Factory>().WithMany().HasForeignKey(r => r.FactoryId).OnDelete(DeleteBehavior.Restrict);
        rate.HasOne<IdentityUser<Guid>>().WithMany().HasForeignKey(r => r.ActorId).OnDelete(DeleteBehavior.Restrict);
        rate.ToTable(t => t.HasCheckConstraint("CK_LaborRate_Nonnegative", """ "HourlyRate" >= 0 """));
        times.HasOne(t => t.Rate).WithMany().HasForeignKey(t => t.RateId).OnDelete(DeleteBehavior.Restrict);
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
