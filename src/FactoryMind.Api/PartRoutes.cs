using System.Security.Claims;
using FactoryMind.Application.SpareParts.Contracts;
using FactoryMind.Application.WorkOrders.Contracts;

namespace FactoryMind.Api;

internal static class PartRoutes
{
    private static OrderScope Scope(ClaimsPrincipal principal, Guid factoryId) =>
        new(Guid.Parse(principal.FindFirstValue("sub")!), factoryId);

    internal static void MapParts(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/factories/{factoryId:guid}/parts").RequireAuthorization()
            .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409);
        group.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "private, no-store";
            if (!context.HttpContext.Request.IsHttps) return Results.Forbid();
            return await next(context);
        });
        group.MapGet("", (ClaimsPrincipal user, Guid factoryId, IParts parts) =>
            parts.Catalog(Scope(user, factoryId)));
        group.MapPost("", async (ClaimsPrincipal user, Guid factoryId, PartInput input, IParts parts) =>
            Results.Json(await parts.Save(Scope(user, factoryId), null, input), statusCode: 201));
        group.MapPut("/{id:guid}", (ClaimsPrincipal user, Guid factoryId, Guid id, PartInput input, IParts parts) =>
            parts.Save(Scope(user, factoryId), id, input));
        group.MapPost("/rates", async (ClaimsPrincipal user, Guid factoryId, RateInput input, IParts parts) =>
        {
            await parts.SetRate(Scope(user, factoryId), input);
            return Results.NoContent();
        });
        group.MapGet("/{id:guid}/movements", (ClaimsPrincipal user, Guid factoryId, Guid id, IParts parts) =>
            parts.Ledger(Scope(user, factoryId), id));
        group.MapPost("/{id:guid}/movements", async (ClaimsPrincipal user, Guid factoryId, Guid id,
            HttpRequest request, MovementInput input, IParts parts) =>
            Results.Ok(new { id = await parts.Move(Scope(user, factoryId), id, input,
                request.Headers["Idempotency-Key"].ToString()) }));
        group.MapGet("/orders/{id:guid}", (ClaimsPrincipal user, Guid factoryId, Guid id, IParts parts) =>
            parts.Materials(Scope(user, factoryId), id));
    }
}
