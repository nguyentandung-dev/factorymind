using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using FactoryMind.Application.Administration;

namespace FactoryMind.Api;

internal static class AdministrationRoutes
{
    private const string Admin = "accounts.provision";
    private static Guid Actor(ClaimsPrincipal principal) => Guid.Parse(principal.FindFirstValue("sub")!);
    private static Scope Caller(ClaimsPrincipal principal) => new(Actor(principal), principal.IsInRole("Admin"));

    private static void Validate(int page, int size, string? q)
    {
        if (page is < 1 or > 1000000 || size is < 1 or > 100 || q?.Length > 160)
            throw new ValidationException();
    }

    internal static void MapAdministration(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1").RequireAuthorization().ProducesProblem(400)
            .ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409);
        api.MapGet("/me", (ClaimsPrincipal user, IUserDirectory directory) => directory.Get(Actor(user)));
        api.MapPut("/me", async (Profile input, ClaimsPrincipal user, IUserDirectory directory) =>
        {
            await directory.UpdateProfile(Actor(user), input);
            return Results.NoContent();
        });
        var users = api.MapGroup("/users").RequireAuthorization(Admin);
        users.MapGet("", (IUserDirectory directory, string? q, int page = 1, int size = 20) =>
        {
            Validate(page, size, q);
            return directory.List(q, page, size);
        });
        users.MapPost("", async (NewAccount input, ClaimsPrincipal user, IUserDirectory directory) =>
            Results.Json(new { id = await directory.Create(Actor(user), input) }, statusCode: 201));
        users.MapPut("/{id:guid}/access", async (Guid id, Assignment[] input, ClaimsPrincipal user, IUserDirectory directory) =>
        {
            await directory.Assign(Actor(user), id, input);
            return Results.NoContent();
        });
        users.MapPost("/{id:guid}/disable", async (Guid id, ClaimsPrincipal user, IUserDirectory directory) =>
        {
            await directory.Disable(Actor(user), id);
            return Results.NoContent();
        });

        MapUnits(api, "/company", "company");
        MapUnits(api, "/factories", "factories");
        MapUnits(api, "/factories/{factoryId:guid}/areas", "areas");
        MapUnits(api, "/factories/{factoryId:guid}/areas/{areaId:guid}/production-lines", "production-lines");
    }

    private static void MapUnits(RouteGroupBuilder api, string path, string kind)
    {
        Location Parent(HttpContext http)
        {
            Guid? Route(string key) => http.Request.RouteValues[key] is string value ? Guid.Parse(value) : null;
            return new(kind, Route("factoryId"), Route("areaId"), Actor(http.User));
        }
        var group = api.MapGroup(path);
        group.MapGet("", (HttpContext http, IOrganization service, string? q, bool? active, int page = 1, int size = 20) =>
        {
            Validate(page, size, q);
            return service.List(Caller(http.User), Parent(http), null, q, active, page, size);
        });
        group.MapGet("/{id:guid}", async (HttpContext http, Guid id, IOrganization service) =>
        {
            var result = await service.List(Caller(http.User), Parent(http), id, null, null, 1, 1);
            return result.Total == 0 ? Results.NotFound() : Results.Ok(result.Items[0]);
        });
        group.MapPut("/{id:guid}", async (HttpContext http, Guid id, UnitInput input, IOrganization service) =>
        {
            await service.Save(Parent(http), id, input);
            return Results.NoContent();
        }).RequireAuthorization(Admin);
        if (kind == "company") return;
        group.MapPost("", async (HttpContext http, UnitInput input, IOrganization service) =>
            Results.Json(new { id = await service.Save(Parent(http), null, input) }, statusCode: 201))
            .RequireAuthorization(Admin);
        group.MapDelete("/{id:guid}", async (HttpContext http, Guid id, IOrganization service) =>
        {
            await service.Delete(Parent(http), id);
            return Results.NoContent();
        }).RequireAuthorization(Admin);
    }
}
