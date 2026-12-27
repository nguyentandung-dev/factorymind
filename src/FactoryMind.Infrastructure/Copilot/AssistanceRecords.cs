using FactoryMind.Infrastructure.Incidents;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FactoryMind.Infrastructure.Copilot;

internal sealed class IncidentSuggestion
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid FactoryId { get; init; }
    public Guid AssetId { get; init; }
    public Guid IncidentId { get; init; }
    public Guid Version { get; init; }
    public required string Category { get; init; }
    public required string Priority { get; init; }
    public required string Evidence { get; init; }
    public required string PromptVersion { get; init; }
    public Guid GeneratedBy { get; init; }
    public DateTimeOffset GeneratedAt { get; init; } = DateTimeOffset.UtcNow;
    public string Decision { get; set; } = "Pending";
    public Guid? ReviewedBy { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public string? Reason { get; set; }
    public string? FinalCategory { get; set; }
    public string? FinalPriority { get; set; }

    public static void Configure(ModelBuilder model)
    {
        var suggestion = model.Entity<IncidentSuggestion>();
        suggestion.HasOne<Incident>().WithMany().HasForeignKey(s => new { s.FactoryId, s.AssetId, s.IncidentId })
            .HasPrincipalKey(i => new { i.FactoryId, i.AssetId, i.Id }).OnDelete(DeleteBehavior.Restrict);
        suggestion.HasOne<IdentityUser<Guid>>().WithMany().HasForeignKey(s => s.GeneratedBy).OnDelete(DeleteBehavior.Restrict);
        suggestion.HasOne<IdentityUser<Guid>>().WithMany().HasForeignKey(s => s.ReviewedBy).OnDelete(DeleteBehavior.Restrict);
        suggestion.Property(s => s.Decision).IsConcurrencyToken();
        suggestion.HasIndex(s => new { s.IncidentId, s.Version }).IsUnique().HasFilter("\"Decision\" = 'Pending'");
        suggestion.ToTable(t => t.HasCheckConstraint("CK_Suggestion_Review", """
            ("Decision" = 'Pending' AND "ReviewedBy" IS NULL AND "ReviewedAt" IS NULL AND "Reason" IS NULL)
            OR ("Decision" IN ('Accepted','Edited','Rejected') AND "ReviewedBy" IS NOT NULL
                AND "ReviewedAt" IS NOT NULL AND "Reason" IS NOT NULL)
            """));
        var report = model.Entity<HandoverReport>();
        report.HasIndex(r => new { r.IncidentId, r.Version }).IsUnique();
        report.HasOne<Incident>().WithMany().HasForeignKey(r => new { r.FactoryId, r.AssetId, r.IncidentId })
            .HasPrincipalKey(i => new { i.FactoryId, i.AssetId, i.Id }).OnDelete(DeleteBehavior.Restrict);
        report.HasOne<IdentityUser<Guid>>().WithMany().HasForeignKey(r => r.ConfirmedBy).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class HandoverReport
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid FactoryId { get; init; }
    public Guid AssetId { get; init; }
    public Guid IncidentId { get; init; }
    public Guid Version { get; init; }
    public required string SourceCode { get; init; }
    public required string PromptVersion { get; init; }
    public required string Title { get; init; }
    public required string Body { get; init; }
    public Guid ConfirmedBy { get; init; }
    public DateTimeOffset ConfirmedAt { get; init; } = DateTimeOffset.UtcNow;
}
