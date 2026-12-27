using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.RegularExpressions;
using FactoryMind.Application.Administration;
using FactoryMind.Application.Assets.Contracts;
using FactoryMind.Domain.Assets;
using FactoryMind.Infrastructure.Identity;
using FactoryMind.Infrastructure.Organization;
using FactoryMind.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FactoryMind.Infrastructure.Assets;

internal sealed class AssetDirectory(FactoryMindDbContext db) : IAssets
{
    private enum Action { Read, Manage, ChangeStatus }

    private async Task Authorize(AssetScope scope, Action action)
    {
        var roles = await (from grant in db.Set<FactoryGrant>()
                           join role in db.Roles on grant.RoleId equals role.Id
                           join site in db.Set<Factory>() on grant.FactoryId equals site.Id
                           where grant.UserId == scope.Actor && site.Id == scope.Factory &&
                               site.Active && site.Company.Active
                           select role.Name).ToArrayAsync();
        if (roles.Length == 0) throw new KeyNotFoundException();
        if (roles.Contains("Manager") || action == Action.ChangeStatus && roles.Contains("Supervisor")) return;
        if (action == Action.Read && roles.Any(r => r is "Operator" or "Technician" or "Supervisor")) return;
        throw new AccessDeniedException();
    }

    private static string Code(string code)
    {
        if (string.IsNullOrWhiteSpace(code) || !Regex.IsMatch(code.Trim(), "^[A-Za-z0-9_-]{1,32}$"))
            throw new ValidationException();
        return code.Trim().ToUpperInvariant();
    }

    private static string Text(string value, int max = 160)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > max || value.Contains('\0'))
            throw new ValidationException();
        return value.Trim();
    }

    private IQueryable<CatalogEntry> Entries(AssetScope scope) =>
        db.Set<CatalogEntry>().Where(c => c.FactoryId == scope.Factory);

    public async Task<CatalogItem[]> Catalog(AssetScope scope)
    {
        await Authorize(scope, Action.Read);
        return await Entries(scope).OrderBy(c => c.Code)
            .Select(c => new CatalogItem(c.Id, c.Kind, c.Code, c.Name, c.Active, c.TypeId, c.ManufacturerId))
            .ToArrayAsync();
    }

    private async Task<CatalogEntry> Entry(AssetScope scope, string kind, Guid? id) =>
        await Entries(scope).SingleOrDefaultAsync(c => c.Id == id && c.Kind == kind) ?? throw new KeyNotFoundException();

    public async Task<Guid> SaveCatalog(AssetScope scope, string kind, Guid? id, CatalogInput input)
    {
        await Authorize(scope, Action.Manage);
        if (kind is not ("types" or "manufacturers" or "models")) throw new KeyNotFoundException();
        if (kind == "models")
        {
            if (input.TypeId == null || input.ManufacturerId == null) throw new ValidationException();
            var type = await Entry(scope, "types", input.TypeId);
            var maker = await Entry(scope, "manufacturers", input.ManufacturerId);
            if ((id == null || input.Active) && (!type.Active || !maker.Active)) throw new ConflictException();
        }
        else if (input.TypeId != null || input.ManufacturerId != null) throw new ValidationException();

        var item = id == null ? new CatalogEntry
        {
            Kind = kind, FactoryId = scope.Factory, TypeId = input.TypeId, ManufacturerId = input.ManufacturerId
        } : await Entry(scope, kind, id);
        if (item.TypeId != input.TypeId || item.ManufacturerId != input.ManufacturerId) throw new ConflictException();
        item.Name = Text(input.Name);
        item.Code = Code(input.Code);
        item.Active = input.Active;
        db.Record(scope.Actor, scope.Factory, "Catalog", item.Id, id == null ? "CREATE" : "UPDATE");
        if (id == null) db.Add(item);
        await db.SaveChangesAsync();
        return item.Id;
    }

    public async Task DeleteCatalog(AssetScope scope, string kind, Guid id)
    {
        await Authorize(scope, Action.Manage);
        var item = await Entry(scope, kind, id);
        if (item.Active) throw new ConflictException();
        db.Record(scope.Actor, scope.Factory, "Catalog", item.Id, "DELETE");
        db.Remove(item);
        await db.SaveChangesAsync();
    }

    private IQueryable<Asset> Visible(AssetScope scope) => db.Set<Asset>().Where(a =>
        a.FactoryId == scope.Factory && a.Line.Area.FactoryId == scope.Factory &&
        a.Line.Active && a.Line.Area.Active && a.Line.Area.Factory.Active && a.Line.Area.Factory.Company.Active);

    private static IQueryable<Asset> Details(IQueryable<Asset> query) => query.AsNoTracking()
        .Include(a => a.Line.Area).Include(a => a.Model.Type).Include(a => a.Model.Manufacturer);

    private static AssetInfo Info(Asset a) => new(a.Id, a.FactoryId, a.Code, a.Name, a.ModelId, a.Model.Name,
        a.Model.Manufacturer!.Name, a.Model.Type!.Name, a.Line.AreaId, a.Line.Area.Name, a.LineId, a.Line.Name,
        a.Serial, a.Criticality, JsonSerializer.Deserialize<Dictionary<string, string>>(a.Metadata)!,
        a.Status.ToString(), a.Version);

    private static EquipmentStatus Parse(string status) =>
        Enum.TryParse<EquipmentStatus>(status, out var value) && Enum.IsDefined(value) && value.ToString() == status
            ? value : throw new ValidationException();

    public async Task<Page<AssetInfo>> List(AssetScope scope, AssetSearch search)
    {
        await Authorize(scope, Action.Read);
        if (search.Page is < 1 or > 1000000 || search.Size is < 1 or > 100 || search.Q?.Length > 160)
            throw new ValidationException();
        var query = Visible(scope);
        if (search.LineId != null) query = query.Where(a => a.LineId == search.LineId);
        if (search.TypeId != null) query = query.Where(a => a.Model.TypeId == search.TypeId);
        if (search.Status != null)
        {
            var status = Parse(search.Status);
            query = query.Where(a => a.Status == status);
        }
        if (!string.IsNullOrWhiteSpace(search.Q))
        {
            var q = Text(search.Q).ToUpperInvariant();
            query = query.Where(a => a.Code.Contains(q) || a.Name.ToUpper().Contains(q) ||
                a.Serial.ToUpper().Contains(q) || a.Line.Name.ToUpper().Contains(q) ||
                a.Model.Name.ToUpper().Contains(q) || a.Model.Manufacturer!.Name.ToUpper().Contains(q) ||
                a.Model.Type!.Name.ToUpper().Contains(q));
        }
        var rows = await Details(query).OrderBy(a => a.Code).Skip((search.Page - 1) * search.Size)
            .Take(search.Size).ToArrayAsync();
        return new(rows.Select(Info).ToArray(), await query.CountAsync());
    }

    public async Task<AssetInfo> Get(AssetScope scope, Guid id)
    {
        await Authorize(scope, Action.Read);
        return Info(await Details(Visible(scope)).SingleOrDefaultAsync(a => a.Id == id) ?? throw new KeyNotFoundException());
    }

    public async Task<Guid> Save(AssetScope scope, Guid? id, AssetInput input)
    {
        await Authorize(scope, Action.Manage);
        var line = await db.Set<ProductionLine>().Include(l => l.Area).SingleOrDefaultAsync(l =>
            l.Id == input.LineId && l.AreaId == input.AreaId && l.Area.FactoryId == scope.Factory)
            ?? throw new KeyNotFoundException();
        var model = await Entries(scope).Include(c => c.Type).Include(c => c.Manufacturer)
            .SingleOrDefaultAsync(c => c.Id == input.ModelId && c.Kind == "models") ?? throw new KeyNotFoundException();
        if (!line.Active || !line.Area.Active || !model.Active || !model.Type!.Active || !model.Manufacturer!.Active)
            throw new ConflictException();
        var asset = id == null ? new Asset { FactoryId = scope.Factory, Status = EquipmentStatus.Operational } :
            await Visible(scope).Include(a => a.Line.Area).SingleOrDefaultAsync(a => a.Id == id) ?? throw new KeyNotFoundException();
        if (asset.Status == EquipmentStatus.Retired || id != null && asset.Version != input.Version)
            throw new ConflictException();
        var previous = asset.Line;
        if (input.Criticality is not ("Low" or "Medium" or "High" or "Critical") || input.Metadata?.Count > 32)
            throw new ValidationException();
        var metadata = new Dictionary<string, string>();
        foreach (var pair in input.Metadata ?? [])
            if (!metadata.TryAdd(Text(pair.Key, 64), Text(pair.Value, 512))) throw new ValidationException();

        asset.Code = Code(input.Code);
        asset.Name = Text(input.Name);
        asset.Serial = Text(input.Serial);
        asset.Criticality = input.Criticality;
        asset.Metadata = JsonSerializer.Serialize(metadata);
        asset.ModelId = model.Id;
        asset.LineId = line.Id;
        if (id == null)
        {
            db.Add(asset);
            await Record(scope, asset, null, "Asset registered", null, line);
        }
        else if (previous.Id != line.Id)
            await Record(scope, asset, asset.Status, Text(input.Reason ?? "", 500), previous, line);
        db.Record(scope.Actor, scope.Factory, "Asset", asset.Id, id == null ? "CREATE" : previous.Id == line.Id ? "UPDATE" : "MOVE");
        await Commit(asset);
        return asset.Id;
    }

    private async Task Commit(Asset asset)
    {
        asset.Version = Guid.NewGuid();
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException) { throw new ConflictException(); }
    }

    private async Task Record(AssetScope scope, Asset asset, EquipmentStatus? from, string reason,
        ProductionLine? previous, ProductionLine next)
    {
        static string Location(ProductionLine line) => $"{line.Area.Name} / {line.Name}";
        var name = await db.Users.Where(u => u.Id == scope.Actor).Select(u => u.UserName).SingleAsync();
        db.Add(new AssetEventRecord
        {
            FromLineId = previous?.Id, ToLineId = next.Id,
            FromLocation = previous == null ? null : Location(previous), ToLocation = Location(next),
            AssetId = asset.Id, ActorId = scope.Actor, Actor = name!, Reason = reason, From = from, To = asset.Status
        });
    }

    public async Task Change(AssetScope scope, Guid id, ChangeStatus input)
    {
        var target = Parse(input.Status);
        await Authorize(scope, target == EquipmentStatus.Retired ? Action.Manage : Action.ChangeStatus);
        var asset = await Visible(scope).Include(a => a.Line.Area).SingleOrDefaultAsync(a => a.Id == id)
            ?? throw new KeyNotFoundException();
        var from = asset.Status;
        if (input.Version != asset.Version || !EquipmentLifecycle.Allows(from, target)) throw new ConflictException();
        db.Record(scope.Actor, scope.Factory, "Asset", id, "STATUS_" + target);
        asset.Status = target;
        await Record(scope, asset, from, Text(input.Reason, 500), asset.Line, asset.Line);
        await Commit(asset);
    }

    public async Task RecordMaintenance(AssetScope scope, Guid id, string reference)
    {
        await Authorize(scope, Action.Read);
        var asset = await Visible(scope).Include(a => a.Line.Area).SingleOrDefaultAsync(a => a.Id == id)
            ?? throw new KeyNotFoundException();
        db.Record(scope.Actor, scope.Factory, "Asset", id, "MAINTENANCE");
        await Record(scope, asset, asset.Status, reference, asset.Line, asset.Line);
    }

    public async Task<AssetEvent[]> History(AssetScope scope, Guid id)
    {
        await Authorize(scope, Action.Read);
        if (!await Visible(scope).AnyAsync(a => a.Id == id)) throw new KeyNotFoundException();
        var events = await db.Set<AssetEventRecord>().Where(e => e.AssetId == id).OrderByDescending(e => e.Id).ToArrayAsync();
        return events.Select(e => new AssetEvent(e.ActorId, e.Actor, e.At, e.From?.ToString(), e.To.ToString(), e.Reason,
            e.FromLineId, e.ToLineId, e.FromLocation, e.ToLocation)).ToArray();
    }
}
