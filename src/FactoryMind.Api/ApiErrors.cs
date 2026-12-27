using System.ComponentModel.DataAnnotations;
using FactoryMind.Application.Administration;
using Microsoft.AspNetCore.Diagnostics;

namespace FactoryMind.Api;

internal sealed class ApiErrors : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        var status = exception switch
        {
            Application.Knowledge.Contracts.UnsupportedScanException => 422,
            Application.Copilot.InferenceUnavailableException => 503,
            Application.Copilot.InferenceBudgetException => 429,
            ValidationException => 400,
            AccessDeniedException => 403,
            KeyNotFoundException => 404,
            ConflictException => 409,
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
            429 => ("budget_exceeded", "Copilot request exceeds configured limits."),
            422 => ("unsupported_scan", "No extractable text. Scanned PDFs are unsupported."),
            413 => ("too_large", "PDF exceeds the upload limit."),
            400 => ("invalid_request", "Check the request format and supplied values."),
            403 => ("forbidden", "This operation is not permitted."),
            409 => ("conflict", "Check unique values, status and references."),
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
