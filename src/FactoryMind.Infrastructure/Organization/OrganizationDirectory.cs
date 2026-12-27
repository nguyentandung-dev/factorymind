using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using FactoryMind.Application.Administration;
using FactoryMind.Infrastructure.Identity;
using FactoryMind.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FactoryMind.Infrastructure.Organization;

internal sealed class OrganizationDirectory(FactoryMindDbContext db) : IOrganization
{
    private IQueryable<Factory> Visible(Scope caller)
    {
        var factories = db.Set<Factory>().AsQueryable();
        return caller.Admin ? factories : factories.Where(f => f.Active && f.Company.Active &&
            db.Set<FactoryGrant>().Any(g => g.UserId == caller.UserId && g.FactoryId == f.Id));
    }

    public async Task<Page<UnitInfo>> List(Scope caller, Location location, Guid? id, string? query,
        bool? active, int page, int size)
    {
        var factories = Visible(caller);
        IQueryable<UnitInfo> units;
        if (location.Kind == "company")
            units = db.Set<Company>().Where(c => caller.Admin || factories.Any(f => f.CompanyId == c.Id))
                .Select(c => new UnitInfo { Id = c.Id, Code = c.Code, Name = c.Name, Active = c.Active });
        else if (location.Kind == "factories")
            units = factories.Select(f => new UnitInfo
                { Id = f.Id, Name = f.Name, Code = f.Code, Active = f.Active, ParentId = f.CompanyId });
        else
        {
            if (!await factories.AnyAsync(f => f.Id == location.FactoryId)) throw new KeyNotFoundException();
            var areas = db.Set<Area>().Where(a => a.FactoryId == location.FactoryId && (caller.Admin || a.Active));
            if (location.Kind == "areas")
                units = areas.Select(a => new UnitInfo
                    { Id = a.Id, Name = a.Name, Code = a.Code, Active = a.Active, ParentId = a.FactoryId });
            else
            {
                if (!await areas.AnyAsync(a => a.Id == location.AreaId)) throw new KeyNotFoundException();
                units = db.Set<ProductionLine>().Where(l => l.AreaId == location.AreaId &&
                    l.Area.FactoryId == location.FactoryId && (caller.Admin || l.Active))
                    .Select(l => new UnitInfo
                        { Id = l.Id, Name = l.Name, Code = l.Code, Active = l.Active, ParentId = l.AreaId });
            }
        }
        if (id.HasValue) units = units.Where(u => u.Id == id);
        if (active.HasValue) units = units.Where(u => u.Active == active);
        if (!string.IsNullOrWhiteSpace(query))
        {
            var term = query.Trim().ToUpperInvariant();
            units = units.Where(u => u.Code.Contains(term) || u.Name.ToUpper().Contains(term));
        }
        return new(await units.OrderBy(u => u.Code).Skip((page - 1) * size).Take(size).ToArrayAsync(),
            await units.CountAsync());
    }

    private async Task<IUnit> Find(Location location, Guid? id)
    {
        IUnit? item = location.Kind switch
        {
            "company" => await db.Set<Company>().SingleOrDefaultAsync(c => c.Id == id),
            "factories" => id == null ? new Factory() : await db.Set<Factory>().FindAsync(id.Value),
            "areas" => id == null ? new Area { FactoryId = location.FactoryId!.Value } :
                await db.Set<Area>().SingleOrDefaultAsync(a => a.Id == id && a.FactoryId == location.FactoryId),
            "production-lines" => id == null ? new ProductionLine { AreaId = location.AreaId!.Value } :
                await db.Set<ProductionLine>().SingleOrDefaultAsync(l => l.Id == id &&
                    l.AreaId == location.AreaId && l.Area.FactoryId == location.FactoryId),
            _ => null
        };
        return item ?? throw new KeyNotFoundException();
    }

    public async Task<Guid> Save(Location location, Guid? id, UnitInput input)
    {
        if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Length > 160 ||
            string.IsNullOrWhiteSpace(input.Code) || !Regex.IsMatch(input.Code.Trim(), @"^[a-zA-Z0-9_-]{1,32}$"))
            throw new ValidationException();

        if (location.FactoryId.HasValue)
        {
            var parent = await db.Set<Factory>().Where(f => f.Id == location.FactoryId)
                .Select(f => new { Active = f.Active && f.Company.Active }).SingleOrDefaultAsync()
                ?? throw new KeyNotFoundException();
            if (location.AreaId.HasValue)
            {
                var area = await db.Set<Area>().SingleOrDefaultAsync(a => a.Id == location.AreaId &&
                    a.FactoryId == location.FactoryId) ?? throw new KeyNotFoundException();
                if (!area.Active && (id == null || input.Active)) throw new ConflictException();
            }
            if (!parent.Active && (id == null || input.Active)) throw new ConflictException();
        }
        else if (location.Kind == "factories" && (id == null || input.Active) &&
            !await db.Set<Company>().AnyAsync(c => c.Active)) throw new ConflictException();

        var item = await Find(location, id);
        item.Name = input.Name.Trim();
        item.Code = input.Code.Trim().ToUpperInvariant();
        item.Active = input.Active;
        db.Record(location.Actor, item is Factory ? item.Id : location.FactoryId, item.GetType().Name, item.Id, id == null ? "CREATE" : "UPDATE");
        if (id == null) db.Add((object)item);
        await db.SaveChangesAsync();
        return item.Id;
    }

    public async Task Delete(Location location, Guid id)
    {
        var item = await Find(location, id);
        if (item is Company || item.Active) throw new ConflictException();
        db.Record(location.Actor, item is Factory ? item.Id : location.FactoryId, item.GetType().Name, item.Id, "DELETE");
        db.Remove((object)item);
        await db.SaveChangesAsync();
    }
}
