using FactoryMind.Application.Identity;
using FactoryMind.Application.Administration;
using Npgsql;
using FactoryMind.Infrastructure.Identity;
using FactoryMind.Infrastructure.Organization;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FactoryMind.Infrastructure.Persistence;

public sealed class FactoryMindDbContext(DbContextOptions<FactoryMindDbContext> options)
    : IdentityDbContext<IdentityUser<Guid>, IdentityRole<Guid>, Guid>(options)
{
    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try { return await base.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateException e) when (e.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ForeignKeyViolation })
        {
            throw new ConflictException();
        }
    }

    internal void Record(Guid actor, Guid? factory, string entity, Guid id, string action) =>
        Add(new AuditEntry(actor, factory, entity, id, action));

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<AuditEntry>().HasIndex(a => new { a.Factory, a.Id });
        var notice = builder.Entity<Notice>();
        notice.HasIndex(n => new { n.Recipient, n.EventKey }).IsUnique();
        notice.HasIndex(n => new { n.Recipient, n.Id });
        Assets.AssetMapping.Configure(builder);
        Incidents.IncidentMapping.Configure(builder);
        WorkOrders.WorkOrderMapping.Configure(builder);
        Maintenance.MaintenancePlan.Configure(builder);
        SpareParts.StockMapping.Configure(builder);
        Knowledge.DocumentVersion.Configure(builder);
        Copilot.ChatSession.Configure(builder);
        Copilot.IncidentSuggestion.Configure(builder);
        builder.Entity<IdentityRole<Guid>>().HasData(
            Permissions.Roles.Select((name, index) => new IdentityRole<Guid>
            {
                Id = Guid.Parse($"00000000-0000-0000-0000-{index + 1:D12}"),
                Name = name, NormalizedName = name.ToUpperInvariant(), ConcurrencyStamp = name
            }));
        var session = builder.Entity<LoginSession>();
        session.HasOne<IdentityUser<Guid>>().WithMany().HasForeignKey(s => s.UserId);
        session.HasIndex(s => new { s.UserId, s.ExpiresAt });
        var token = builder.Entity<RefreshGrant>();
        token.HasKey(t => t.Digest);
        token.Property(t => t.Digest).HasMaxLength(64);
        token.HasOne<LoginSession>().WithMany().HasForeignKey(t => t.SessionId);
        builder.Entity<Factory>().Property(f => f.Name).HasMaxLength(160);
        var grant = builder.Entity<FactoryGrant>();
        grant.HasKey(g => new { g.UserId, g.FactoryId, g.RoleId });
        grant.HasOne<Factory>().WithMany().HasForeignKey(g => g.FactoryId).OnDelete(DeleteBehavior.Restrict);
        grant.HasOne<IdentityUserRole<Guid>>().WithMany().HasForeignKey(g => new { g.UserId, g.RoleId });
        var user = builder.Entity<IdentityUser<Guid>>();
        user.Property<bool>("Disabled");
        user.Property<string>("DisplayName").HasMaxLength(100);
        user.HasIndex(u => u.NormalizedEmail).IsUnique();
        builder.Entity<PrivilegeChange>().HasIndex(c => new { c.TargetId, c.At });
        builder.Entity<Company>().HasData(new Company());
        builder.Entity<Company>().ToTable(t => t.HasCheckConstraint("CK_SingleCompany", $"\"Id\" = '{Company.Root}'"));
        builder.Entity<Factory>().HasOne(f => f.Company).WithMany().HasForeignKey(f => f.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<Factory>().HasIndex(f => f.Code).IsUnique();
        builder.Entity<Area>().HasOne(a => a.Factory).WithMany().HasForeignKey(a => a.FactoryId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<Area>().HasIndex(a => new { a.FactoryId, a.Code }).IsUnique();
        builder.Entity<ProductionLine>().HasOne(l => l.Area).WithMany().HasForeignKey(l => l.AreaId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<ProductionLine>().HasIndex(l => new { l.AreaId, l.Code }).IsUnique();
        foreach (var type in new[] { typeof(Company), typeof(Factory), typeof(Area), typeof(ProductionLine) })
        {
            builder.Entity(type).Property(nameof(IUnit.Code)).HasMaxLength(32);
            builder.Entity(type).Property(nameof(IUnit.Name)).HasMaxLength(160);
        }
    }
}
