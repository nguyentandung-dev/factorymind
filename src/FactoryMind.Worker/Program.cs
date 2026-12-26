using FactoryMind.Application;
using FactoryMind.Infrastructure;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddApplication().AddInfrastructure(builder.Configuration);
builder.Services.AddHostedService<Worker>();

await builder.Build().RunAsync();

internal sealed class Worker : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
}
