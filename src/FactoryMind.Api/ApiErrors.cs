using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Diagnostics;

namespace FactoryMind.Api;

internal sealed class ApiErrors : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        var status = exception switch
        {
            ValidationException => 400,
            BadHttpRequestException badRequest => badRequest.StatusCode,
            _ => 500
        };
        await Problem(context, status).ExecuteAsync(context);
        return true;
    }

    internal static IResult Problem(HttpContext context, int status)
    {
        var (code, detail) = status switch
        {
            400 => ("invalid_request", "Check the request format and supplied values."),
            404 => ("not_found", "The requested resource was not found."),
            405 => ("method_not_allowed", "This HTTP method is not supported here."),
            503 => ("not_ready", "The service is not ready."),
            500 => ("internal_error", "An unexpected error occurred."),
            _ => ("request_failed", "The request could not be completed.")
        };
        return Results.Problem(statusCode: status, detail: detail,
            extensions: new Dictionary<string, object?>
            {
                ["code"] = code,
                ["correlationId"] = context.TraceIdentifier
            });
    }
}
