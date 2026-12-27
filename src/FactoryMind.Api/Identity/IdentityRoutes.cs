using System.Security.Claims;
using FactoryMind.Application.Identity;
using Microsoft.AspNetCore.Authorization;
using static FactoryMind.Api.AccessTokens;

namespace FactoryMind.Api;

internal static class IdentityRoutes
{
    private const string Cookie = "__Host-factorymind-refresh";

    internal sealed class Login
    {
        public required string Username { get; init; }
        public required string Password { get; init; }
    }

    private static CookieOptions CookieSettings(DateTimeOffset? expiry = null) => new()
    {
        HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict, Path = "/", Expires = expiry
    };

    private static Guid UserId(ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue("sub")!);

    private static IResult Issue(HttpContext context, SessionIssue? issued, TokenIssuer tokens)
    {
        if (issued == null) return Results.Unauthorized();
        context.Response.Cookies.Append(Cookie, issued.Refresh, CookieSettings(issued.Expiry));
        return Results.Ok(new { accessToken = tokens.Create(issued.Identity), expiresIn = 300,
            sessionId = issued.Identity.SessionId });
    }

    internal static void MapIdentityRoutes(this WebApplication app)
    {
        var auth = app.MapGroup("/api/v1/auth").ProducesProblem(400).ProducesProblem(401)
            .ProducesProblem(403).ProducesProblem(503);
        var tokensAvailable = app.Services.GetRequiredService<TokenIssuer>().Enabled;
        app.UseWhen(context => context.Request.Path.StartsWithSegments("/api/v1/auth"), branch =>
            branch.Use(async (http, next) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            // Same-origin clients only. Cross-origin scripts cannot send this header without CORS.
            if (!http.Request.IsHttps ||
                (!HttpMethods.IsGet(http.Request.Method) && http.Request.Headers["X-FactoryMind-Request"] != "1") ||
                http.Request.Headers["Sec-Fetch-Site"] == "cross-site")
                http.Response.StatusCode = 403;
            else if (!tokensAvailable)
                http.Response.StatusCode = 503;
            else
                await next(http);
        }));

        auth.MapPost("/login", async (Login input, HttpContext http, IAccounts accounts, TokenIssuer tokens) =>
        {
            if (string.IsNullOrWhiteSpace(input.Username) || string.IsNullOrEmpty(input.Password) ||
                input.Username.Length > 256 || input.Password.Length > 256) return Results.BadRequest();
            return Issue(http, await accounts.LoginAsync(input.Username, input.Password), tokens);
        }).RequireRateLimiting(RequestPolicy.Login).ProducesProblem(429);

        auth.MapPost("/refresh", async (HttpContext http, IAccounts accounts, TokenIssuer tokens) =>
        {
            var value = http.Request.Cookies[Cookie];
            return string.IsNullOrEmpty(value) ? Results.Unauthorized() :
                Issue(http, await accounts.RotateAsync(value), tokens);
        });

        auth.MapPost("/logout", async (HttpContext http, IAccounts accounts) =>
        {
            if (http.Request.Cookies[Cookie] is { } value) await accounts.LogoutAsync(value);
            http.Response.Cookies.Delete(Cookie, CookieSettings());
            return Results.NoContent();
        });

        auth.MapDelete("/sessions/{id:guid}", async (Guid id, ClaimsPrincipal user, IAccounts accounts) =>
        {
            await accounts.RevokeAsync(UserId(user), id);
            return Results.NoContent();
        }).RequireAuthorization();

        auth.MapGet("/session", (ClaimsPrincipal user) =>
            Results.Ok(new { sessionId = user.FindFirstValue("sid") })).RequireAuthorization();

        var scope = app.MapGroup("/api/v1/access").RequireAuthorization()
            .ProducesProblem(401).ProducesProblem(403).ProducesProblem(404);
        scope.MapGet("/administration", () => Results.NoContent()).RequireAuthorization("accounts.provision");
        scope.MapGet("/factories", (ClaimsPrincipal user, IAccounts accounts) =>
            accounts.FactoriesAsync(UserId(user)));
        scope.MapGet("/factories/{id:guid}", async (Guid id, ClaimsPrincipal user, IAccounts accounts) =>
        {
            var match = await accounts.FactoriesAsync(UserId(user), id);
            return match.Length == 0 ? Results.NotFound() : Results.Ok(match[0]);
        });
        scope.MapGet("/factories/{id:guid}/permissions/{permission}", async (Guid id, string permission,
            ClaimsPrincipal user, IAuthorizationService authorization) =>
        {
            if (!Permissions.RequiredRole.TryGetValue(permission, out var role)) return Results.NotFound();
            if (!user.IsInRole(role)) return Results.Forbid();
            var result = await authorization.AuthorizeAsync(user, id, permission);
            return result.Succeeded ? Results.NoContent() : Results.NotFound();
        });
    }
}
