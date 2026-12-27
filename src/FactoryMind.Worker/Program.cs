using FactoryMind.Application;
using FactoryMind.Application.Maintenance.Contracts;
using FactoryMind.Infrastructure;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddApplication().AddInfrastructure(builder.Configuration);
builder.Services.AddHostedService<Worker>();
builder.Services.AddHostedService<NotificationWorker>();
builder.Services.AddHostedService<IngestionWorker>();

await builder.Build().RunAsync();

internal sealed class Worker(IServiceScopeFactory scopes, IConfiguration configuration, ILogger<Worker> log)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (string.IsNullOrWhiteSpace(configuration.GetConnectionString("FactoryMind")))
        {
            log.LogWarning("Maintenance scheduler disabled. No database configured.");
            return;
        }
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        do
        {
            for (int i = 0; i < 32 && !stoppingToken.IsCancellationRequested; i++)
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    if (!await scope.ServiceProvider.GetRequiredService<IGeneration>().RunNext(stoppingToken)) break;
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
                catch (Exception error)
                {
                    log.LogError("Maintenance generation failed ({ErrorType}). Retrying eligible plans next tick.",
                        error.GetType().Name);
                    break;
                }
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
