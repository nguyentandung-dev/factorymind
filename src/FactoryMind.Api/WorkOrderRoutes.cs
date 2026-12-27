using System.Security.Claims;
using FactoryMind.Application.WorkOrders.Contracts;

namespace FactoryMind.Api;

internal static class WorkOrderRoutes
{
    private static OrderScope Scope(ClaimsPrincipal principal, Guid factoryId) =>
        new(Guid.Parse(principal.FindFirstValue("sub")!), factoryId);

    internal static void MapWorkOrders(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/factories/{factoryId:guid}/work-orders").RequireAuthorization()
            .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409);
        group.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "private, no-store";
            if (!context.HttpContext.Request.IsHttps) return Results.Forbid();
            return await next(context);
        });
        group.MapGet("", (Guid factoryId, ClaimsPrincipal user, IWorkOrders orders,
            bool mine = false, int page = 1, int size = 20) => orders.List(Scope(user, factoryId), mine, page, size));
        group.MapGet("/technicians", (Guid factoryId, ClaimsPrincipal user, IWorkOrders orders) =>
            orders.Technicians(Scope(user, factoryId)));
        group.MapGet("/{id:guid}", (Guid factoryId, Guid id, ClaimsPrincipal user, IWorkOrders orders) =>
            orders.Get(Scope(user, factoryId), id));
        group.MapPost("", async (Guid factoryId, HttpContext http, NewOrder input, IWorkOrders orders) =>
        {
            var (order, created) = await orders.Create(Scope(http.User, factoryId),
                http.Request.Headers["Idempotency-Key"].ToString(), input);
            return Results.Json(order, statusCode: created ? 201 : 200);
        });
        group.MapPost("/{id:guid}/approve", async (Guid factoryId, Guid id, ClaimsPrincipal user,
            Approval input, IWorkOrders orders, HttpRequest request) =>
        {
            await orders.Approve(Scope(user, factoryId), id, input, request.Headers["Idempotency-Key"].ToString());
            return Results.NoContent();
        });
        group.MapPost("/{id:guid}/assign", async (Guid factoryId, Guid id, ClaimsPrincipal user,
            AssignOrder input, IWorkOrders orders, HttpRequest request) =>
        {
            await orders.Assign(Scope(user, factoryId), id, input, request.Headers["Idempotency-Key"].ToString());
            return Results.NoContent();
        });
        group.MapPost("/{id:guid}/{action}", async (Guid factoryId, Guid id, string action, ClaimsPrincipal user,
            WorkCommand input, IWorkOrders orders, HttpRequest request) =>
        {
            await orders.Execute(Scope(user, factoryId), id, action, input, request.Headers["Idempotency-Key"].ToString());
            return Results.NoContent();
        });
    }
}
