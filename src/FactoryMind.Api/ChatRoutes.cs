using System.Security.Claims;
using FactoryMind.Application.Copilot;
using FactoryMind.Application.Knowledge.Contracts;

namespace FactoryMind.Api;

internal static class ChatRoutes
{
    private static LibraryScope Scope(ClaimsPrincipal user, Guid factoryId) =>
        new(Guid.Parse(user.FindFirstValue("sub")!), factoryId);

    public static void MapChat(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/factories/{factoryId:guid}/chat").RequireAuthorization();
        group.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            http.Response.Headers.CacheControl = "private, no-store";
            http.Response.Headers.XContentTypeOptions = "nosniff";
            return http.Request.IsHttps ? await next(context) : Results.Forbid();
        });
        group.MapGet("", (ClaimsPrincipal user, Guid factoryId, IChat chat, CancellationToken token) =>
            chat.List(Scope(user, factoryId), token));
        group.MapPost("", async (ClaimsPrincipal user, Guid factoryId, IChat chat, StartChat input, CancellationToken token) =>
            Results.Json(await chat.Start(Scope(user, factoryId), input, token), statusCode: 201));
        group.MapGet("/{session:guid}/messages", (ClaimsPrincipal user, Guid factoryId, Guid session,
            IChat chat, CancellationToken token) => chat.History(Scope(user, factoryId), session, token));
        group.MapPost("/{session:guid}/messages", (ClaimsPrincipal user, Guid factoryId, Guid session,
            IChat chat, AskChat input, CancellationToken token) => chat.Ask(Scope(user, factoryId), session, input, token));
        group.MapGet("/{session:guid}/messages/{message:guid}/citations/{version:guid}/{ordinal:int}",
            async (ClaimsPrincipal user, HttpResponse response, Guid factoryId, Guid session, Guid message,
                Guid version, int ordinal, IChat chat, CancellationToken token) =>
            {
                var file = await chat.Open(Scope(user, factoryId), session, message, version, ordinal, token);
                response.Headers["X-Source-Page"] = file.Page.ToString(System.Globalization.CultureInfo.InvariantCulture);
                return Results.File(file.Bytes, "application/pdf", $"{version}.pdf");
            });
    }
}
