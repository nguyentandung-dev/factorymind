using System.Security.Claims;
using FactoryMind.Application.Incidents.Contracts;

namespace FactoryMind.Api;

internal static class IncidentRoutes
{
    private static IncidentScope Scope(ClaimsPrincipal user, Guid factoryId) =>
        new(Guid.Parse(user.FindFirstValue("sub")!), factoryId);

    internal static void MapIncidents(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/factories/{factoryId:guid}/incidents").RequireAuthorization()
            .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409);
        group.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "private, no-store";
            if (!context.HttpContext.Request.IsHttps) return Results.Forbid();
            return await next(context);
        });
        group.MapGet("", (Guid factoryId, ClaimsPrincipal user, IIncidents incidents, [AsParameters] IncidentSearch search) =>
            incidents.List(Scope(user, factoryId), search));
        group.MapGet("/assets", (Guid factoryId, ClaimsPrincipal user, IIncidents incidents) =>
            incidents.ReportedAssets(Scope(user, factoryId)));
        group.MapGet("/{id:guid}", (Guid factoryId, Guid id, ClaimsPrincipal user, IIncidents incidents) =>
            incidents.Get(Scope(user, factoryId), id));
        group.MapPost("", async (Guid factoryId, ReportInput input, ClaimsPrincipal user, IIncidents incidents) =>
            Results.Json(await incidents.Report(Scope(user, factoryId), input), statusCode: 201));
        group.MapPost("/{id:guid}/triage", async (Guid factoryId, Guid id, TriageInput input,
            ClaimsPrincipal user, IIncidents incidents) =>
        {
            await incidents.Triage(Scope(user, factoryId), id, input);
            return Results.NoContent();
        });
        group.MapPost("/{id:guid}/disposition", async (Guid factoryId, Guid id, DispositionInput input,
            ClaimsPrincipal user, IIncidents incidents) =>
        {
            await incidents.Decide(Scope(user, factoryId), id, input);
            return Results.NoContent();
        });
        group.MapPost("/{id:guid}/photos", async (Guid factoryId, Guid id, HttpContext context, IIncidents incidents) =>
        {
            var request = context.Request;
            if (request.Headers.ContainsKey("Content-Disposition") || request.Query.Count != 0)
                throw new System.ComponentModel.DataAnnotations.ValidationException();
            var photo = await incidents.Upload(Scope(context.User, factoryId), id, request.ContentType,
                request.Body, context.RequestAborted);
            return Results.Json(new { id = photo }, statusCode: 201);
        });
        group.MapGet("/{id:guid}/photos/{photoId:guid}", async (Guid factoryId, Guid id, Guid photoId,
            HttpContext context, IIncidents incidents) =>
        {
            var bytes = await incidents.Download(Scope(context.User, factoryId), id, photoId);
            context.Response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(bytes, "image/jpeg", $"photo-{photoId:N}.jpg");
        });
    }
}
