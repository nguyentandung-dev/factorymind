using System.Security.Claims;
using FactoryMind.Application.Identity;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace FactoryMind.Api;

internal static class AccessTokens
{
    private const string Issuer = "FactoryMind.Identity";
    private const string Audience = "FactoryMind.Api";

    internal static void AddAccessTokens(this IServiceCollection services, IConfiguration configuration)
    {
        var encoded = configuration["Jwt:SigningKey"];
        var key = string.IsNullOrWhiteSpace(encoded) ? null : new SymmetricSecurityKey(Convert.FromBase64String(encoded));
        if (key is { KeySize: < 256 }) throw new InvalidOperationException("JWT key must be at least 256 bits.");
        var enabled = key != null && !string.IsNullOrWhiteSpace(configuration.GetConnectionString("FactoryMind"));
        services.AddSingleton(new TokenIssuer(enabled ? key : null));
        if (enabled)
        {
            services.AddScoped<SessionEvents>();
            services.AddScoped<IAuthorizationHandler, FactoryScopeHandler>();
        }
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
        {
            options.MapInboundClaims = false;
            options.IncludeErrorDetails = false;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidIssuer = Issuer, ValidAudience = Audience, IssuerSigningKey = key,
                ValidAlgorithms = [SecurityAlgorithms.HmacSha256], ClockSkew = TimeSpan.Zero,
                ValidateIssuerSigningKey = true, ValidateLifetime = true,
                ValidateIssuer = true, ValidateAudience = true, RoleClaimType = ClaimTypes.Role
            };
            if (enabled) options.EventsType = typeof(SessionEvents);
            else options.Events.OnTokenValidated = context =>
            {
                context.Fail("Authentication unavailable.");
                return Task.CompletedTask;
            };
        });
        services.AddAuthorization(options =>
        {
            options.AddPolicy("accounts.provision", p => p.RequireRole("Admin"));
            foreach (var (permission, role) in Permissions.RequiredRole)
                options.AddPolicy(permission, p => p.RequireAuthenticatedUser().RequireRole(role)
                    .AddRequirements(new FactoryScope(role)));
        });
    }

    private sealed class SessionEvents(IAccounts accounts) : JwtBearerEvents
    {
        public override async Task TokenValidated(TokenValidatedContext context)
        {
            var principal = context.Principal!;
            if (!context.Request.IsHttps ||
                !Guid.TryParse(principal.FindFirstValue("sub"), out var userId) ||
                !Guid.TryParse(principal.FindFirstValue("sid"), out var sessionId))
            {
                context.Fail("Invalid session.");
                return;
            }
            var current = await accounts.AuthenticateAsync(userId, sessionId);
            if (current == null) context.Fail("Inactive session.");
            else
            {
                // Never trust stale role claims from the access token.
                var identity = new ClaimsIdentity("FactoryMind");
                identity.AddClaim(new Claim("sub", userId.ToString()));
                identity.AddClaim(new Claim("sid", sessionId.ToString()));
                identity.AddClaims(current.Roles.Select(role => new Claim(ClaimTypes.Role, role)));
                context.Principal = new ClaimsPrincipal(identity);
            }
        }
    }

    private sealed record FactoryScope(string Role) : IAuthorizationRequirement;

    private sealed class FactoryScopeHandler(IAccounts accounts)
        : AuthorizationHandler<FactoryScope, Guid>
    {
        protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context,
            FactoryScope requirement, Guid factoryId)
        {
            if (!context.User.IsInRole(requirement.Role) ||
                !Guid.TryParse(context.User.FindFirstValue("sub"), out var userId)) return;
            if ((await accounts.FactoriesAsync(userId, factoryId, requirement.Role)).Length != 0)
                context.Succeed(requirement);
        }
    }

    internal sealed class TokenIssuer(SymmetricSecurityKey? key)
    {
        public bool Enabled => key != null;

        public string Create(SessionIdentity identity) =>
            new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
            {
                Issuer = Issuer, Audience = Audience,
                Expires = DateTime.UtcNow.AddMinutes(5),
                SigningCredentials = new SigningCredentials(key!, SecurityAlgorithms.HmacSha256),
                Claims = new Dictionary<string, object>
                {
                    ["sub"] = identity.UserId.ToString(), ["sid"] = identity.SessionId.ToString(),
                    ["jti"] = Guid.NewGuid().ToString()
                }
            });
    }
}
