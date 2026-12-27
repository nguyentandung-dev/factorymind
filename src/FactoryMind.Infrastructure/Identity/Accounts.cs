using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FactoryMind.Application.Administration;
using FactoryMind.Application.Identity;
using FactoryMind.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FactoryMind.Infrastructure.Identity;

internal sealed class Accounts(FactoryMindDbContext db, UserManager<IdentityUser<Guid>> users) : IAccounts
{
    public async Task<bool> ProvisionAsync(string name, string password, string role, Guid? factoryId)
    {
        if (!Permissions.Roles.Contains(role) || (role == "Admin") != (factoryId is null))
            return false;

        await using var transaction = await db.Database.BeginTransactionAsync();
        if (factoryId.HasValue && !await db.Set<Factory>().AnyAsync(f => f.Id == factoryId && f.Active && f.Company.Active))
            return false;

        var user = new IdentityUser<Guid> { Id = Guid.NewGuid(), UserName = name, LockoutEnabled = true };
        if (!(await users.CreateAsync(user, password)).Succeeded ||
            !(await users.AddToRoleAsync(user, role)).Succeeded)
            return false;

        if (factoryId.HasValue)
        {
            db.Add(new FactoryGrant
            {
                UserId = user.Id, FactoryId = factoryId.Value,
                RoleId = await db.Roles.Where(r => r.Name == role).Select(r => r.Id).SingleAsync()
            });
        }
        // Guid.Empty identifies the offline provisioning command, never an HTTP caller.
        db.Record(Guid.Empty, factoryId, "Account", user.Id, "PROVISION");
        db.Add(new PrivilegeChange
        {
            ActorId = Guid.Empty, TargetId = user.Id, Action = "provisioned", Before = "[]",
            After = JsonSerializer.Serialize(new[] { new Assignment(role, factoryId) })
        });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return true;
    }

    public async Task<SessionIssue?> LoginAsync(string name, string password)
    {
        // Serialize changes to the failed-attempt counter for this account.
        await using var transaction = await db.Database.BeginTransactionAsync();
        var user = await db.Users.FromSqlInterpolated(
            $"""SELECT * FROM "AspNetUsers" WHERE "NormalizedUserName" = {users.NormalizeName(name)} FOR UPDATE""")
            .SingleOrDefaultAsync();
        if (user == null || db.Entry(user).Property<bool>("Disabled").CurrentValue || await users.IsLockedOutAsync(user))
        {
            users.PasswordHasher.HashPassword(new IdentityUser<Guid>(), password);
            return null;
        }
        if (!await users.CheckPasswordAsync(user, password))
        {
            await users.AccessFailedAsync(user);
            await transaction.CommitAsync();
            return null;
        }
        if (!(await users.ResetAccessFailedCountAsync(user)).Succeeded) return null;

        var session = new LoginSession
        {
            Id = Guid.NewGuid(), UserId = user.Id, SecurityStamp = user.SecurityStamp!,
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(7)
        };
        db.Add(session);
        var issued = await IssueAsync(session, user);
        await transaction.CommitAsync();
        return issued;
    }

    private static string Digest(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private async Task<SessionIssue> IssueAsync(LoginSession session, IdentityUser<Guid> user)
    {
        var secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        db.Add(new RefreshGrant { Digest = Digest(secret), SessionId = session.Id });
        await db.SaveChangesAsync();
        var identity = new SessionIdentity(user.Id, session.Id, (await users.GetRolesAsync(user)).ToArray());
        return new SessionIssue(identity, secret, session.ExpiresAt);
    }

    private IQueryable<LoginSession> Active =>
        db.Set<LoginSession>().Where(s => s.RevokedAt == null && s.ExpiresAt > DateTimeOffset.UtcNow);

    private async Task<IdentityUser<Guid>?> OwnerAsync(LoginSession session) =>
        await db.Users.SingleOrDefaultAsync(u => u.Id == session.UserId &&
            !EF.Property<bool>(u, "Disabled") && u.SecurityStamp == session.SecurityStamp &&
            (!u.LockoutEnabled || u.LockoutEnd == null || u.LockoutEnd <= DateTimeOffset.UtcNow));

    public async Task<SessionIdentity?> AuthenticateAsync(Guid userId, Guid sessionId)
    {
        var session = await Active.SingleOrDefaultAsync(s => s.Id == sessionId && s.UserId == userId);
        if (session == null || await OwnerAsync(session) is not { } user) return null;
        return new SessionIdentity(userId, sessionId, (await users.GetRolesAsync(user)).ToArray());
    }

    public async Task<SessionIssue?> RotateAsync(string refresh)
    {
        var digest = Digest(refresh);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var grant = db.Set<RefreshGrant>().Where(t => t.Digest == digest);
        var session = await Active.SingleOrDefaultAsync(s => grant.Any(t => t.SessionId == s.Id));
        if (session == null || await OwnerAsync(session) is not { } user) return null;

        // PostgreSQL rechecks the predicate after any competing UPDATE commits.
        var won = await grant.Where(t => !t.Consumed).ExecuteUpdateAsync(
            update => update.SetProperty(t => t.Consumed, true));
        if (won == 0)
        {
            // Reuse of a spent token invalidates the entire session, including its latest successor.
            await RevokeAsync(user.Id, session.Id);
            await transaction.CommitAsync();
            return null;
        }

        var issued = await IssueAsync(session, user);
        await transaction.CommitAsync();
        return issued;
    }

    public Task RevokeAsync(Guid userId, Guid sessionId) =>
        Active.Where(s => s.Id == sessionId && s.UserId == userId)
            .ExecuteUpdateAsync(update => update.SetProperty(s => s.RevokedAt, DateTimeOffset.UtcNow));

    public Task LogoutAsync(string refresh)
    {
        var digest = Digest(refresh);
        return Active.Where(s => db.Set<RefreshGrant>().Any(t => t.Digest == digest && t.SessionId == s.Id))
            .ExecuteUpdateAsync(update => update.SetProperty(s => s.RevokedAt, DateTimeOffset.UtcNow));
    }

    public Task<FactoryInfo[]> FactoriesAsync(Guid userId, Guid? factoryId, string? role)
    {
        var grants = db.Set<FactoryGrant>().Where(g => g.UserId == userId);
        if (role != null)
            grants = grants.Where(g => db.Roles.Any(r => r.Id == g.RoleId && r.Name == role));
        var factories = db.Set<Factory>().Where(f => f.Active && f.Company.Active && grants.Any(g => g.FactoryId == f.Id));
        if (factoryId.HasValue) factories = factories.Where(f => f.Id == factoryId);
        return factories.OrderBy(f => f.Name).Select(f => new FactoryInfo(f.Id, f.Name)).ToArrayAsync();
    }
}
