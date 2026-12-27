using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using FactoryMind.Application.Administration;
using FactoryMind.Application.Identity;
using FactoryMind.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FactoryMind.Infrastructure.Identity;

internal sealed class UserDirectory(FactoryMindDbContext db, UserManager<IdentityUser<Guid>> manager) : IUserDirectory
{
    private IQueryable<IdentityUser<Guid>> Users => db.Users.AsNoTracking();

    private async Task<Account[]> Read(IQueryable<IdentityUser<Guid>> query)
    {
        var rows = await query.Select(u => new
        {
            u.Id, u.UserName, u.Email,
            Name = EF.Property<string>(u, "DisplayName"),
            Disabled = EF.Property<bool>(u, "Disabled")
        }).ToArrayAsync();
        var ids = rows.Select(u => u.Id).ToArray();
        var access = await (from membership in db.UserRoles
                            join role in db.Roles on membership.RoleId equals role.Id
                            join grant in db.Set<FactoryGrant>() on new { membership.UserId, membership.RoleId }
                                equals new { grant.UserId, grant.RoleId } into grants
                            from grant in grants.DefaultIfEmpty()
                            where ids.Contains(membership.UserId)
                            select new { membership.UserId, role.Name, Factory = (Guid?)grant.FactoryId })
            .ToArrayAsync();
        return rows.Select(u => new Account(u.Id, u.UserName!, u.Email, u.Name, u.Disabled,
            access.Where(a => a.UserId == u.Id).Select(a => new Assignment(a.Name!, a.Factory)).ToArray())).ToArray();
    }

    public async Task<Account> Get(Guid id) =>
        (await Read(Users.Where(u => u.Id == id))).SingleOrDefault() ?? throw new KeyNotFoundException();

    public async Task<Page<Account>> List(string? query, int page, int size)
    {
        var users = Users;
        if (!string.IsNullOrWhiteSpace(query))
        {
            var term = query.Trim().ToUpperInvariant();
            users = users.Where(u => u.NormalizedUserName!.Contains(term) || u.NormalizedEmail!.Contains(term) ||
                EF.Property<string>(u, "DisplayName").ToUpper().Contains(term));
        }
        return new(await Read(users.OrderBy(u => u.NormalizedUserName).Skip((page - 1) * size).Take(size)),
            await users.CountAsync());
    }

    private void SetProfile(IdentityUser<Guid> user, Profile input)
    {
        if (input == null || string.IsNullOrWhiteSpace(input.DisplayName) || input.DisplayName.Length > 100 ||
            string.IsNullOrWhiteSpace(input.Email) || input.Email.Length > 256 ||
            !new EmailAddressAttribute().IsValid(input.Email.Trim())) throw new ValidationException();
        var email = input.Email.Trim();
        if (user.Email != email) user.EmailConfirmed = false;
        user.Email = email;
        user.NormalizedEmail = manager.NormalizeEmail(email);
        db.Entry(user).Property<string>("DisplayName").CurrentValue = input.DisplayName.Trim();
    }

    private async Task<IdentityUser<Guid>> Lock(Guid id) =>
        await db.Users.FromSqlInterpolated($"""SELECT * FROM "AspNetUsers" WHERE "Id" = {id} FOR UPDATE""")
            .SingleOrDefaultAsync() ?? throw new KeyNotFoundException();

    public async Task UpdateProfile(Guid actor, Profile profile)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        var user = await Lock(actor);
        db.Record(actor, null, "Account", actor, "PROFILE");
        SetProfile(user, profile);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    private async Task ApplyAccess(Guid id, Assignment[] access)
    {
        if (access is not { Length: > 0 and <= 100 } ||
            access.Any(a => a == null || !Permissions.Roles.Contains(a.Role) ||
                (a.Role == "Admin") != (a.FactoryId == null)) || access.Distinct().Count() != access.Length)
            throw new ValidationException();
        var factoryIds = access.Where(a => a.FactoryId.HasValue).Select(a => a.FactoryId!.Value).Distinct().ToArray();
        if (await db.Set<Factory>().CountAsync(f => factoryIds.Contains(f.Id) && f.Active && f.Company.Active)
            != factoryIds.Length) throw new ValidationException();

        var roles = await db.Roles.ToDictionaryAsync(r => r.Name!, r => r.Id);
        await db.UserRoles.Where(r => r.UserId == id).ExecuteDeleteAsync();
        foreach (var group in access.GroupBy(a => a.Role))
        {
            var role = roles[group.Key];
            db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = id, RoleId = role });
            foreach (var item in group.Where(a => a.FactoryId.HasValue))
                db.Add(new FactoryGrant { UserId = id, FactoryId = item.FactoryId!.Value, RoleId = role });
        }
    }

    private void Audit(Guid actor, Guid target, string action, Assignment[] before, Assignment[] after)
    {
        db.Record(actor, null, "Account", target, action.ToUpperInvariant());
        db.Add(new PrivilegeChange
        {
            ActorId = actor, TargetId = target, Action = action,
            Before = JsonSerializer.Serialize(before), After = JsonSerializer.Serialize(after)
        });
    }

    public async Task<Guid> Create(Guid actor, NewAccount input)
    {
        if (string.IsNullOrWhiteSpace(input.Username) || input.Username.Length > 256 ||
            string.IsNullOrEmpty(input.Password) || input.Password.Length > 256) throw new ValidationException();
        await using var tx = await db.Database.BeginTransactionAsync();
        var user = new IdentityUser<Guid> { Id = Guid.NewGuid(), UserName = input.Username.Trim(), LockoutEnabled = true };
        var result = await manager.CreateAsync(user, input.Password);
        if (!result.Succeeded)
        {
            if (result.Errors.Any(e => e.Code == "DuplicateUserName")) throw new ConflictException();
            throw new ValidationException();
        }
        SetProfile(user, input.Profile);
        await ApplyAccess(user.Id, input.Access);
        Audit(actor, user.Id, "created", [], input.Access);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return user.Id;
    }

    public Task Assign(Guid actor, Guid target, Assignment[] access) =>
        Change(actor, target, access ?? throw new ValidationException());

    public Task Disable(Guid actor, Guid target) => Change(actor, target, null);

    private async Task Change(Guid actor, Guid target, Assignment[]? access)
    {
        if (actor == target) throw new AccessDeniedException();
        await using var tx = await db.Database.BeginTransactionAsync();
        var user = await Lock(target);
        var previous = await Get(target);
        if (previous.Disabled) throw new ConflictException();
        if (access == null)
            db.Entry(user).Property<bool>("Disabled").CurrentValue = true;
        else
            await ApplyAccess(target, access);
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        await db.Set<LoginSession>().Where(s => s.UserId == target && s.RevokedAt == null)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.RevokedAt, DateTimeOffset.UtcNow));
        Audit(actor, target, access == null ? "disabled" : "assigned", previous.Access, access ?? []);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }
}
