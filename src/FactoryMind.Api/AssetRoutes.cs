using System.Security.Claims;
using FactoryMind.Application.Assets.Contracts;

namespace FactoryMind.Api;

internal static class AssetRoutes
{
    private static AssetScope Scope(ClaimsPrincipal user, Guid factoryId) =>
        new(Guid.Parse(user.FindFirstValue("sub")!), factoryId);

    internal static void MapAssets(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/factories/{factoryId:guid}/assets").RequireAuthorization()
            .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409);
        group.MapGet("/catalog", (Guid factoryId, ClaimsPrincipal user, IAssets service) =>
            service.Catalog(Scope(user, factoryId)));
        group.MapPost("/catalog/{kind}", async (Guid factoryId, string kind, CatalogInput input,
            ClaimsPrincipal user, IAssets service) =>
            Results.Json(new { id = await service.SaveCatalog(Scope(user, factoryId), kind, null, input) }, statusCode: 201));
        group.MapPut("/catalog/{kind}/{id:guid}", async (Guid factoryId, string kind, Guid id,
            CatalogInput input, ClaimsPrincipal user, IAssets service) =>
        {
            await service.SaveCatalog(Scope(user, factoryId), kind, id, input);
            return Results.NoContent();
        });
        group.MapDelete("/catalog/{kind}/{id:guid}", async (Guid factoryId, string kind, Guid id,
            ClaimsPrincipal user, IAssets service) =>
        {
            await service.DeleteCatalog(Scope(user, factoryId), kind, id);
            return Results.NoContent();
        });

        group.MapGet("", (Guid factoryId, ClaimsPrincipal user, IAssets service, [AsParameters] AssetSearch search) =>
            service.List(Scope(user, factoryId), search));
        group.MapGet("/{id:guid}", (Guid factoryId, Guid id, ClaimsPrincipal user, IAssets service) =>
            service.Get(Scope(user, factoryId), id));
        group.MapPost("", async (Guid factoryId, AssetInput input, ClaimsPrincipal user, IAssets service) =>
            Results.Json(new { id = await service.Save(Scope(user, factoryId), null, input) }, statusCode: 201));
        group.MapPut("/{id:guid}", async (Guid factoryId, Guid id, AssetInput input, ClaimsPrincipal user, IAssets service) =>
        {
            await service.Save(Scope(user, factoryId), id, input);
            return Results.NoContent();
        });
        group.MapPost("/{id:guid}/status", async (Guid factoryId, Guid id, ChangeStatus input,
            ClaimsPrincipal user, IAssets service) =>
        {
            await service.Change(Scope(user, factoryId), id, input);
            return Results.NoContent();
        });
        group.MapGet("/{id:guid}/history", (Guid factoryId, Guid id, ClaimsPrincipal user, IAssets service) =>
            service.History(Scope(user, factoryId), id));
    }
}
