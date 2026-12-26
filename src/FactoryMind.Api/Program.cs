using FactoryMind.Application;
using FactoryMind.Application.SystemInfo;
using FactoryMind.Infrastructure;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddApplication().AddInfrastructure(builder.Configuration);
builder.Services.AddHealthChecks();

var app = builder.Build();
app.MapHealthChecks("/health");
app.MapGet("/api/v1/system/info", (SystemInfoService service) => service.GetInfo());
app.Run();

public partial class Program { }
