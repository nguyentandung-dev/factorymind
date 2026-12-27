using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Text.Json;
using System.Text.RegularExpressions;
using FactoryMind.Application.Administration;
using FactoryMind.Application.Assets.Contracts;
using FactoryMind.Application.Identity;
using FactoryMind.Application.SpareParts.Contracts;
using FactoryMind.Application.WorkOrders.Contracts;
using FactoryMind.Domain.SpareParts;
using FactoryMind.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FactoryMind.Infrastructure.SpareParts;

internal sealed class Parts(FactoryMindDbContext db, IAccounts accounts, IAssets assets, IMaterialsOrders orders) : IParts
{
    private async Task Authorize(OrderScope scope, bool manage)
    {
        if ((await accounts.FactoriesAsync(scope.Actor, scope.Factory, "Manager")).Length > 0) return;
        if (!manage && (await accounts.FactoriesAsync(scope.Actor, scope.Factory, "Supervisor")).Length > 0) return;
        if ((await accounts.FactoriesAsync(scope.Actor, scope.Factory)).Length == 0) throw new KeyNotFoundException();
        throw new AccessDeniedException();
    }

    private static string Text(string? value, int limit)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > limit || value.Any(char.IsControl))
            throw new ValidationException();
        return value.Trim();
    }

    private static string Currency(string value)
    {
        var code = Text(value, 3).ToUpperInvariant();
        return code.Length == 3 && code.All(char.IsAsciiLetter) ? code : throw new ValidationException();
    }

    private static PartInfo Info(SparePart p) => new(p.Id, p.Code, p.Name, p.Unit, p.OnHand, p.Minimum,
        p.UnitCost, p.Currency, p.Models.Select(m => m.ModelId).Order().ToArray(), p.Version);

    private IQueryable<SparePart> Stock(OrderScope scope) =>
        db.Set<SparePart>().Where(p => p.FactoryId == scope.Factory);
    private IQueryable<StockMovement> Moves(OrderScope scope) =>
        db.Set<StockMovement>().Where(m => m.FactoryId == scope.Factory);

    public async Task<StockCatalog> Catalog(OrderScope scope)
    {
        await Authorize(scope, false);
        var parts = await Stock(scope).Include(p => p.Models).OrderBy(p => p.Code).AsNoTracking().ToArrayAsync();
        return new(parts.Select(Info).ToArray(), await orders.Rates(scope.Factory));
    }

    public async Task<PartInfo> Save(OrderScope scope, Guid? partId, PartInput input)
    {
        await Authorize(scope, true);
        var code = Text(input.Code, 32).ToUpperInvariant();
        var unit = Text(input.Unit, 16);
        if (!Regex.IsMatch(code, "^[A-Z0-9_-]+$") || !Inventory.Quantity(input.Minimum) ||
            !Inventory.Price(input.UnitCost) || input.ModelIds is not { Length: <= 250 } ||
            input.ModelIds.Distinct().Count() != input.ModelIds.Length) throw new ValidationException();
        var models = await assets.Catalog(new(scope.Actor, scope.Factory));
        if (input.ModelIds.Any(id => !models.Any(m => m.Id == id && m.Kind == "models" && m.Active)))
            throw new ValidationException();
        SparePart part;
        if (partId.HasValue)
        {
            part = await Stock(scope).Include(p => p.Models).SingleOrDefaultAsync(p => p.Id == partId)
                ?? throw new KeyNotFoundException();
            if (part.Version != input.Version || code != part.Code || unit != part.Unit) throw new ConflictException();
        }
        else
        {
            if (input.Version != null) throw new ValidationException();
            part = new SparePart { FactoryId = scope.Factory, Code = code, Unit = unit };
            db.Add(part);
        }
        part.Name = Text(input.Name, 160);
        part.Minimum = input.Minimum;
        part.UnitCost = input.UnitCost;
        part.Currency = Currency(input.Currency);
        part.Version = Guid.NewGuid();
        foreach (var old in part.Models.Where(m => !input.ModelIds.Contains(m.ModelId)).ToArray())
        {
            part.Models.Remove(old);
            db.Remove(old);
        }
        foreach (var model in input.ModelIds.Except(part.Models.Select(m => m.ModelId)).ToArray())
            part.Models.Add(new PartModel { FactoryId = scope.Factory, PartId = part.Id, ModelId = model });
        db.Record(scope.Actor, scope.Factory, "SparePart", part.Id, partId == null ? "CREATE" : "UPDATE");
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException) { throw new ConflictException(); }
        return Info(part);
    }

    public async Task SetRate(OrderScope scope, RateInput input)
    {
        await Authorize(scope, true);
        if (!Inventory.Price(input.HourlyRate)) throw new ValidationException();
        await orders.SetRate(scope, input.HourlyRate, Currency(input.Currency));
    }

    public async Task<MovementInfo[]> Ledger(OrderScope scope, Guid partId)
    {
        await Authorize(scope, false);
        var part = await Stock(scope).SingleOrDefaultAsync(p => p.Id == partId) ?? throw new KeyNotFoundException();
        var entries = await Moves(scope).Where(m => m.PartId == partId).OrderByDescending(m => m.Sequence).ToArrayAsync();
        return Lines(entries, new Dictionary<Guid, SparePart> { [part.Id] = part }, true);
    }

    private static MovementInfo[] Lines(StockMovement[] entries, Dictionary<Guid, SparePart> parts, bool financial)
    {
        var returned = entries.Where(m => m.IssueId.HasValue).GroupBy(m => m.IssueId!.Value)
            .ToDictionary(g => g.Key, g => g.Sum(m => m.Delta));
        return entries.Select(m => new MovementInfo(m.Id, m.PartId, parts[m.PartId].Code, parts[m.PartId].Unit,
            m.Kind, m.Delta, financial ? m.Balance : null, financial ? m.UnitCost : null, financial ? m.Currency : null,
            m.OrderId, m.IssueId, m.ActorId, m.At, m.Reason,
            m.Kind == "ISSUE" ? -m.Delta - returned.GetValueOrDefault(m.Id) : null)).ToArray();
    }

    public async Task<Guid> Move(OrderScope scope, Guid partId, MovementInput input, string key)
    {
        if (string.IsNullOrEmpty(key) || key.Length > 128 ||
            key.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.' or ':')) ||
            input.Kind is not ("ADJUST" or "ISSUE" or "RETURN") || input.Quantity == 0 ||
            !Inventory.Quantity(decimal.Abs(input.Quantity)) || (input.Kind != "ADJUST" && input.Quantity < 0) ||
            (input.Kind == "RETURN") != input.IssueId.HasValue ||
            (input.Kind != "ADJUST") != input.OrderId.HasValue ||
            input.OrderId.HasValue != input.Version.HasValue) throw new ValidationException();
        var reason = Text(input.Reason, 500);
        await using var tx = await db.Database.BeginTransactionAsync();
        // Serialize role changes, command retries, lifecycle decisions, then the physical stock row.
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT "Id" FROM "AspNetUsers" WHERE "Id" = {scope.Actor} FOR SHARE""");
        var resource = $"stock:{scope.Factory}:{scope.Actor}:{key}";
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({resource}, 0))");
        MaterialsOrder? order = null;
        if (input.OrderId is Guid id) order = await orders.Inspect(scope, id, true);
        else await Authorize(scope, true);
        var payload = JsonSerializer.Serialize(new
        {
            partId, input.Kind, input.Reason, input.OrderId, input.IssueId, input.Version,
            Quantity = input.Quantity.ToString("G29", System.Globalization.CultureInfo.InvariantCulture)
        });
        var previous = await Moves(scope).SingleOrDefaultAsync(m => m.ActorId == scope.Actor && m.Key == key);
        if (previous != null)
        {
            if (previous.Payload != payload) throw new ConflictException();
            return previous.Id;
        }
        if (order != null && order.Version != input.Version) throw new ConflictException();
        var part = await db.Set<SparePart>().FromSqlInterpolated($"""
            SELECT * FROM "SparePart" WHERE "Id" = {partId} AND "FactoryId" = {scope.Factory} FOR UPDATE
            """).SingleOrDefaultAsync() ?? throw new KeyNotFoundException();
        var price = part.UnitCost;
        var currency = part.Currency;
        if (input.Kind == "ISSUE")
        {
            var asset = await assets.Get(new(scope.Actor, scope.Factory), order!.AssetId);
            var models = db.Set<PartModel>().Where(m => m.PartId == part.Id);
            if (asset.Status == "Retired" || (await models.AnyAsync() && !await models.AnyAsync(m => m.ModelId == asset.ModelId)))
                throw new ConflictException();
        }
        if (input.IssueId is Guid issueId)
        {
            var issue = await Moves(scope).SingleOrDefaultAsync(m => m.Id == issueId && m.Kind == "ISSUE" &&
                m.PartId == partId && m.OrderId == input.OrderId) ?? throw new KeyNotFoundException();
            var returned = await Moves(scope).Where(m => m.IssueId == issueId).SumAsync(m => m.Delta);
            if (returned + input.Quantity > -issue.Delta) throw new ConflictException();
            price = issue.UnitCost;
            currency = issue.Currency;
        }
        var delta = input.Kind == "ISSUE" ? -input.Quantity : input.Quantity;
        part.OnHand = Inventory.Balance(part.OnHand, delta) ?? throw new ConflictException();
        part.Version = Guid.NewGuid();
        var movement = new StockMovement
        {
            FactoryId = scope.Factory, PartId = partId, ActorId = scope.Actor, Kind = input.Kind, Reason = reason,
            OrderId = input.OrderId, IssueId = input.IssueId, Delta = delta, Balance = part.OnHand,
            UnitCost = price, Currency = currency, Key = key, Payload = payload
        };
        db.Record(scope.Actor, scope.Factory, "SparePart", partId, movement.Kind);
        db.Add(movement);
        if (input.OrderId is Guid orderId)
            await orders.RecordMovement(scope, orderId, input.Kind,
                $"{part.Code} · {input.Quantity} {part.Unit} · {reason} · {movement.Id}");
        else await db.SaveChangesAsync();
        await tx.CommitAsync();
        return movement.Id;
    }

    public async Task<OrderMaterials> Materials(OrderScope scope, Guid orderId)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        var order = await orders.Inspect(scope, orderId, false);
        var moves = await Moves(scope).Where(m => m.OrderId == orderId).OrderByDescending(m => m.Sequence).ToArrayAsync();
        var used = moves.Select(m => m.PartId).Distinct().ToArray();
        var parts = await Stock(scope).Where(p => used.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
        AvailablePart[] available = [];
        if (order.Status == "IN_PROGRESS")
        {
            var asset = await assets.Get(new(scope.Actor, scope.Factory), order.AssetId);
            if (asset.Status != "Retired")
                available = await Stock(scope).Where(p => p.OnHand > 0 &&
                    (!p.Models.Any() || p.Models.Any(m => m.ModelId == asset.ModelId)))
                    .OrderBy(p => p.Code).Select(p => new AvailablePart(p.Id, p.Code, p.Name, p.Unit, p.OnHand)).ToArrayAsync();
        }
        var costs = order.Supervisor ? Costs(await orders.ConfirmedLabor(scope, orderId), moves, order.Status == "CLOSED") : null;
        await tx.CommitAsync();
        return new(order.Version, available, Lines(moves, parts, order.Supervisor), costs);
    }

    private static CostReport Costs(LaborSnapshot[] entries, StockMovement[] moves, bool final)
    {
        var lines = entries.Select(e => new LaborLine(e,
            e.HourlyRate is decimal rate ? Inventory.Labor(e.End - e.Start, rate) : null)).ToArray();
        var labor = lines.Where(l => l.Amount.HasValue).GroupBy(l => l.Entry.Currency!)
            .ToDictionary(g => g.Key, g => g.Sum(l => l.Amount!.Value));
        var parts = moves.GroupBy(m => m.Currency).ToDictionary(g => g.Key, g => g.Sum(m => -m.Delta * m.UnitCost));
        var totals = labor.Keys.Union(parts.Keys).Order().Select(currency =>
        {
            var time = labor.GetValueOrDefault(currency);
            var stock = parts.GetValueOrDefault(currency);
            return new CostTotal(currency, time, stock, time + stock);
        }).ToArray();
        return new(lines, totals, lines.Count(l => !l.Amount.HasValue), final);
    }
}
