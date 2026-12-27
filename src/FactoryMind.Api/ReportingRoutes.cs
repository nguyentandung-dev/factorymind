using System.Security.Claims;
using FactoryMind.Infrastructure;

namespace FactoryMind.Api;

internal static class ReportingRoutes
{
    private static Guid Actor(ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue("sub")!);

    internal static void MapReporting(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1").RequireAuthorization();
        group.AddEndpointFilter(async (ctx, next) =>
        {
            ctx.HttpContext.Response.Headers.CacheControl = "private, no-store";
            if (!ctx.HttpContext.Request.IsHttps) return Results.Forbid();
            return await next(ctx);
        });
        group.MapGet("/notifications", (ClaimsPrincipal user, Reporting service, long? before, bool unread = false) =>
            service.Notifications(Actor(user), before, unread));
        group.MapPut("/notifications/{id:long}", async (ClaimsPrincipal user, Reporting service, long id, ReadState state) =>
        {
            await service.Mark(Actor(user), id, state.Read);
            return Results.NoContent();
        });
        group.MapGet("/factories/{factoryId:guid}/dashboard", (ClaimsPrincipal user, Reporting service,
            Guid factoryId, DateOnly from, DateOnly to) => service.Dashboard(Actor(user), factoryId, from, to))
            .RequireAuthorization(policy => policy.RequireRole("Manager"));
        group.MapGet("/audit", (Reporting service, Guid? factory, Guid? actor, string? action, string? entity,
            Guid? entityId, DateOnly? from, DateOnly? to, long? before, int size = 50) =>
            service.Audit(factory, actor, action, entity, entityId, from, to, before, size))
            .RequireAuthorization(policy => policy.RequireRole("Admin"));
    }

    private sealed record ReadState(bool Read);
}
