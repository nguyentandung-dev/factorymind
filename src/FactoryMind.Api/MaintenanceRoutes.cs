using System.Security.Claims;
using FactoryMind.Application.Maintenance.Contracts;
using FactoryMind.Application.WorkOrders.Contracts;

namespace FactoryMind.Api;

internal static class MaintenanceRoutes
{
    private static OrderScope Scope(ClaimsPrincipal principal, Guid factoryId) =>
        new(Guid.Parse(principal.FindFirstValue("sub")!), factoryId);

    internal static void MapMaintenance(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/factories/{factoryId:guid}/maintenance").RequireAuthorization();
        group.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "private, no-store";
            if (!context.HttpContext.Request.IsHttps) return Results.Forbid();
            return await next(context);
        });
        group.MapGet("", (ClaimsPrincipal user, Guid factoryId, DateOnly month, Guid? assetId, IPlans plans) =>
            plans.Month(Scope(user, factoryId), month, assetId));
        group.MapPost("", async (ClaimsPrincipal user, Guid factoryId, PlanInput input, IPlans plans) =>
            Results.Json(await plans.Save(Scope(user, factoryId), null, input), statusCode: 201));
        group.MapPut("/{id:guid}", (ClaimsPrincipal user, Guid factoryId, Guid id, PlanInput input, IPlans plans) =>
            plans.Save(Scope(user, factoryId), id, input));
        group.MapGet("/{id:guid}/history", (ClaimsPrincipal user, Guid factoryId, Guid id, IPlans plans) =>
            plans.History(Scope(user, factoryId), id));
    }
}
