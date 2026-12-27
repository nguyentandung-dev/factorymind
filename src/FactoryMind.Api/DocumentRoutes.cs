using System.Security.Claims;
using FactoryMind.Application.Knowledge.Contracts;

namespace FactoryMind.Api;

internal static class DocumentRoutes
{
    private static LibraryScope Scope(ClaimsPrincipal user, Guid factoryId) =>
        new(Guid.Parse(user.FindFirstValue("sub")!), factoryId);

    internal static void MapDocuments(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/factories/{factoryId:guid}/documents").RequireAuthorization();
        group.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            http.Response.Headers.CacheControl = "private, no-store";
            http.Response.Headers.XContentTypeOptions = "nosniff";
            if (!http.Request.IsHttps) return Results.Forbid();
            return await next(context);
        });
        group.MapGet("", (ClaimsPrincipal user, Guid factoryId, IDocuments docs) => docs.List(Scope(user, factoryId)));
        group.MapPost("", async (ClaimsPrincipal user, Guid factoryId, Guid? documentId, string title,
            [Microsoft.AspNetCore.Mvc.FromQuery] Guid[] models, HttpRequest request, IDocuments docs, CancellationToken token) =>
        {
            if (request.Headers.ContainsKey("Content-Disposition")) return Results.BadRequest();
            if (!string.Equals(request.ContentType, "application/pdf", StringComparison.OrdinalIgnoreCase))
                return Results.StatusCode(415);
            if (request.ContentLength > 10 * 1024 * 1024) return Results.StatusCode(413);
            var id = await docs.Upload(Scope(user, factoryId), documentId, title, models, request.Body, token);
            return Results.Json(new { id }, statusCode: 201);
        }).RequireRateLimiting(RequestPolicy.Upload).ProducesProblem(429);
        group.MapPost("/{id:guid}/{action}", async (ClaimsPrincipal user, Guid factoryId, Guid id,
            string action, IDocuments docs) =>
        {
            await docs.Change(Scope(user, factoryId), id, action);
            return Results.NoContent();
        });
        group.MapGet("/ingestion", (ClaimsPrincipal user, Guid factoryId, IIngestion jobs, CancellationToken token) =>
            jobs.Status(Scope(user, factoryId), token));
        group.MapPost("/{id:guid}/retry", async (ClaimsPrincipal user, Guid factoryId, Guid id,
            IIngestion jobs, CancellationToken token) =>
        {
            await jobs.Retry(Scope(user, factoryId), id, token);
            return Results.NoContent();
        });
        group.MapPost("/search", (ClaimsPrincipal user, Guid factoryId, SimilarityQuery query,
            IIngestion jobs, CancellationToken token) => jobs.Search(Scope(user, factoryId), query, token));
        group.MapGet("/{id:guid}/file", async (ClaimsPrincipal user, Guid factoryId, Guid id, IDocuments docs) =>
            Results.File(await docs.Download(Scope(user, factoryId), id), "application/pdf", $"{id}.pdf"));
        group.MapGet("/{id:guid}/chunks", (ClaimsPrincipal user, Guid factoryId, Guid id, IDocuments docs) =>
            docs.Read(Scope(user, factoryId), id, true));
        group.MapGet("/{id:guid}/preview", (ClaimsPrincipal user, Guid factoryId, Guid id, IDocuments docs) =>
            docs.Read(Scope(user, factoryId), id, false));
    }
}
