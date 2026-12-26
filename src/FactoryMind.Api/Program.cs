using FactoryMind.Api;
using FactoryMind.Application;
using FactoryMind.Application.SystemInfo;
using FactoryMind.Infrastructure;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.OpenApi;

var builder = WebApplication.CreateBuilder(args);
// Only emit the API's allowlisted fields. Framework diagnostics can include raw URLs and exceptions.
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole();
builder.Logging.AddFilter((category, _) => category == typeof(RequestLogging).FullName);
builder.Services.AddApplication().AddInfrastructure(builder.Configuration);
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiErrors>();
builder.Services.AddOpenApi(options => options.AddOperationTransformer((operation, _, _) =>
{
    operation.Parameters ??= [];
    operation.Parameters.Add(new OpenApiParameter
    {
        Name = RequestLogging.Header,
        In = ParameterLocation.Header,
        Description = "Optional UUID. The response includes this ID or a generated one.",
        Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "uuid" }
    });
    return Task.CompletedTask;
}));

var app = builder.Build();
app.UseMiddleware<RequestLogging>();
app.UseExceptionHandler();
app.UseStatusCodePages(context =>
    ApiErrors.Problem(context.HttpContext, context.HttpContext.Response.StatusCode)
        .ExecuteAsync(context.HttpContext));

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwaggerUI(options =>
    {
        options.RoutePrefix = "docs";
        options.SwaggerEndpoint("/openapi/v1.json", "FactoryMind v1");
    });
}

var api = app.MapGroup("")
    .ProducesProblem(400)
    .ProducesProblem(500);
api.MapGet("/health", (HttpContext context) =>
    {
        context.Response.Headers.CacheControl = "no-store";
        return Results.Text("Healthy");
    })
    .WithSummary("Check API liveness without contacting PostgreSQL")
    .Produces<string>(200, "text/plain");
api.MapGet("/ready", Readiness)
    .WithSummary("Check PostgreSQL connectivity")
    .Produces<string>(200, "text/plain")
    .ProducesProblem(503);
api.MapGet("/api/v1/system/info", (SystemInfoService service) => service.GetInfo())
    .WithSummary("Get the public application name");
app.Run();

static async Task<IResult> Readiness(HttpContext context, HealthCheckService checks)
{
    context.Response.Headers.CacheControl = "no-store";
    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
    timeout.CancelAfter(TimeSpan.FromSeconds(3));
    try
    {
        var report = await checks.CheckHealthAsync(timeout.Token);
        if (report.Status == HealthStatus.Healthy)
            return Results.Text("Healthy");
    }
    catch (OperationCanceledException) when (!context.RequestAborted.IsCancellationRequested)
    {
        // A timed-out dependency is unavailable.
    }
    return ApiErrors.Problem(context, 503);
}

public partial class Program { }
