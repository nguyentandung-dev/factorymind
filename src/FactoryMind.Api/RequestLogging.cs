using System.Diagnostics;

namespace FactoryMind.Api;

internal sealed class RequestLogging(RequestDelegate next, ILogger<RequestLogging> logger)
{
    internal const string Header = "X-Correlation-ID";

    public async Task InvokeAsync(HttpContext context)
    {
        var start = Stopwatch.GetTimestamp();
        var supplied = context.Request.Headers[Header];
        var valid = Guid.TryParseExact(supplied.ToString(), "D", out var id);
        context.TraceIdentifier = (valid ? id : Guid.NewGuid()).ToString("D");
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[Header] = context.TraceIdentifier;
            return Task.CompletedTask;
        });

        if (supplied.Count > 0 && !valid)
            await ApiErrors.Problem(context, 400).ExecuteAsync(context);
        else
            await next(context);

        var status = context.Response.StatusCode;
        var route = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? "unmatched";
        logger.Log(status >= 500 ? LogLevel.Error : LogLevel.Information,
            "Request {CorrelationId} {Route} returned {StatusCode} in {ElapsedMs} ms",
            context.TraceIdentifier, route, status, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
    }
}
