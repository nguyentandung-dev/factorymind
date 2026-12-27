using FactoryMind.Application.Maintenance.Contracts;
using FactoryMind.Domain.Maintenance;
using Microsoft.EntityFrameworkCore;

namespace FactoryMind.Infrastructure.Maintenance;

internal sealed class MaintenancePlan
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid FactoryId { get; init; }
    public Guid AssetId { get; init; }
    public string Asset { get; set; } = "";
    public Guid OwnerId { get; set; }
    public Guid Version { get; set; }
    public string Title { get; set; } = "";
    public string Frequency { get; set; } = "";
    public int Interval { get; set; }
    public DateOnly Start { get; set; }
    public string TimeZone { get; set; } = "";
    public int DueDays { get; set; }
    public string[] Checklist { get; set; } = [];
    public bool Active { get; set; }
    public DateOnly Next { get; set; }
    public DateOnly? Last { get; set; }
    public DateOnly? ResumedOn { get; set; }
    public DateTimeOffset AvailableAt { get; set; }
    public int Attempts { get; set; }
    public Guid? Claim { get; set; }

    public Schedule Rule() => new(Start, Frequency, Interval, TimeZoneInfo.FindSystemTimeZoneById(TimeZone), DueDays);
    public PlanInput Settings() => new(AssetId, Title, Start, Frequency, Interval, TimeZone, DueDays, Checklist, Active, Version);
    public void ScheduleNext(Schedule rule, DateOnly from)
    {
        Next = rule.OnOrAfter(from);
        AvailableAt = rule.Midnight(Next);
        Attempts = 0;
        Claim = null;
    }

    public static void Configure(ModelBuilder model)
    {
        var plan = model.Entity<MaintenancePlan>();
        plan.HasIndex(p => new { p.Active, p.AvailableAt });
        plan.HasIndex(p => new { p.FactoryId, p.AssetId });
        plan.Property(p => p.Version).IsConcurrencyToken();
        var occurrence = model.Entity<MaintenanceOccurrence>();
        occurrence.HasKey(o => new { o.PlanId, o.Day });
        occurrence.HasIndex(o => o.OrderId).IsUnique();
        occurrence.HasOne<MaintenancePlan>().WithMany().HasForeignKey(o => o.PlanId).OnDelete(DeleteBehavior.Restrict);
        var history = model.Entity<PlanRevision>();
        history.HasOne<MaintenancePlan>().WithMany().HasForeignKey(h => h.PlanId).OnDelete(DeleteBehavior.Restrict);
        history.HasIndex(h => new { h.PlanId, h.Id });
    }
}

internal sealed class MaintenanceOccurrence
{
    public Guid PlanId { get; init; }
    public DateOnly Day { get; init; }
    public Guid OrderId { get; init; }
    public DateTimeOffset ScheduledAt { get; init; }
    public DateTimeOffset DueAt { get; init; }
    public required string Snapshot { get; init; }
}

internal sealed class PlanRevision
{
    public long Id { get; init; }
    public Guid PlanId { get; init; }
    public Guid ActorId { get; init; }
    public required string Actor { get; init; }
    public DateTimeOffset At { get; init; }
    public required string Snapshot { get; init; }
}
