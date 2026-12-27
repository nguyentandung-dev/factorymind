using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace FactoryMind.Api;

internal static class RequestPolicy
{
    public const string Login = "login";
    public const string Upload = "upload";

    public static void AddRequestLimits(this IServiceCollection services)
    {
        services.AddRateLimiter(options =>
        {
            options.AddPolicy(Login, http => RateLimitPartition.GetFixedWindowLimiter(
                http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 30, Window = TimeSpan.FromSeconds(10), QueueLimit = 0
                }));
            // Bound request buffers as well as the separate image and PDF decoder slots.
            options.AddConcurrencyLimiter(Upload, limit =>
            {
                limit.PermitLimit = 4;
                limit.QueueLimit = 0;
            });
            options.OnRejected = async (context, token) =>
            {
                var http = context.HttpContext;
                var seconds = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var wait)
                    ? Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds)) : 1;
                http.Response.Headers.RetryAfter = seconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
                await Results.Problem(statusCode: 429, detail: "Too many requests. Please retry later.",
                    extensions: new Dictionary<string, object?>
                    {
                        ["code"] = "rate_limited", ["correlationId"] = http.TraceIdentifier
                    }).ExecuteAsync(http);
            };
        });
    }

    public static async Task Protect(HttpContext http, RequestDelegate next)
    {
        var request = http.Request;
        var api = request.Path.StartsWithSegments("/api");
        http.Response.OnStarting(() =>
        {
            var headers = http.Response.Headers;
            if (api) headers.CacheControl = "private, no-store";
            headers.XContentTypeOptions = "nosniff";
            headers["Referrer-Policy"] = "no-referrer";
            headers["X-Frame-Options"] = "DENY";
            headers["Content-Security-Policy"] = "frame-ancestors 'none'; base-uri 'none'; form-action 'self'";
            return Task.CompletedTask;
        });

        // Native clients may omit browser metadata. Never grant cross-origin browser access.
        if (api && ((request.Headers.TryGetValue("Origin", out var origin) &&
                !string.Equals(origin.ToString(), $"{request.Scheme}://{request.Host}", StringComparison.OrdinalIgnoreCase)) ||
            (request.Headers.TryGetValue("Sec-Fetch-Site", out var site) &&
                site.ToString() is not ("same-origin" or "none"))))
        {
            await ApiErrors.Problem(http, 403).ExecuteAsync(http);
            return;
        }
        await next(http);
    }
}
