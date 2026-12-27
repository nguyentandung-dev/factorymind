using FactoryMind.Api;
using FactoryMind.Application;
using FactoryMind.Application.Identity;
using FactoryMind.Application.SystemInfo;
using FactoryMind.Infrastructure;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.OpenApi;

if (args is ["extract-pdf"])
{
    Environment.ExitCode = FactoryMind.Infrastructure.Knowledge.PdfParser.Extract();
    return;
}

var builder = WebApplication.CreateBuilder(args);
// Only emit the API's allowlisted fields. Framework diagnostics can include raw URLs and exceptions.
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole();
builder.Logging.AddFilter((category, _) => category == typeof(RequestLogging).FullName ||
    category == typeof(FactoryMind.Infrastructure.Copilot.InferenceBudget).FullName);
builder.Services.AddApplication().AddInfrastructure(builder.Configuration);
builder.Services.AddAccessTokens(builder.Configuration);
builder.Services.AddRequestLimits();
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
if (args is ["provision-account"])
{
    // Operator-only command. No password in arguments, application logs or HTTP endpoints.
    if (!Console.IsInputRedirected)
        throw new InvalidOperationException("Provide account details through redirected standard input.");
    var name = Console.ReadLine();
    var role = Console.ReadLine();
    var factory = Console.ReadLine();
    var password = Console.ReadLine();
    await using var scope = app.Services.CreateAsyncScope();
    var accounts = scope.ServiceProvider.GetRequiredService<IAccounts>();
    if (string.IsNullOrWhiteSpace(name) || role == null || factory == null ||
        string.IsNullOrEmpty(password) || password.Length > 256 ||
        (factory.Length > 0 && !Guid.TryParse(factory, out _)) ||
        !await accounts.ProvisionAsync(name, password, role, factory.Length == 0 ? null : Guid.Parse(factory)))
    {
        Console.Error.WriteLine("Account provisioning failed.");
        Environment.ExitCode = 1;
    }
    return;
}
app.Use(RequestPolicy.Protect);
app.UseMiddleware<RequestLogging>();
app.UseExceptionHandler();
app.UseAuthentication();
app.UseStatusCodePages(context =>
    ApiErrors.Problem(context.HttpContext, context.HttpContext.Response.StatusCode)
        .ExecuteAsync(context.HttpContext));

app.UseAuthorization();
app.UseRateLimiter();
app.MapIdentityRoutes();
app.MapAdministration();
app.MapAssets();
app.MapIncidents();
app.MapWorkOrders();
app.MapMaintenance();
app.MapParts();
app.MapDocuments();
app.MapChat();
app.MapReporting();

// Serve a built SPA only from an explicitly configured local development directory.
if (app.Environment.IsDevelopment() && app.Configuration["PreviewRoot"] is { Length: > 0 } root)
{
    var files = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(Path.GetFullPath(root));
    app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
    app.UseStaticFiles(new StaticFileOptions { FileProvider = files });
}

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
