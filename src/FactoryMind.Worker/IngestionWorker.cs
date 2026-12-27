using FactoryMind.Application.Knowledge.Contracts;

internal sealed class IngestionWorker(IServiceScopeFactory scopes, IConfiguration configuration,
    ILogger<IngestionWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (string.IsNullOrWhiteSpace(configuration.GetConnectionString("FactoryMind"))) return;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(3));
        do
        {
            for (var i = 0; i < 16 && !stoppingToken.IsCancellationRequested; i++)
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    if (!await scope.ServiceProvider.GetRequiredService<IIngestion>().RunNext(stoppingToken)) break;
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
                catch (Exception error)
                {
                    log.LogWarning("Document ingestion failed ({ErrorType}).", error.GetType().Name);
                    break;
                }
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
