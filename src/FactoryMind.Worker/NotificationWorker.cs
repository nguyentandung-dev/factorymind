using FactoryMind.Infrastructure;

internal sealed class NotificationWorker(IServiceScopeFactory scopes, IConfiguration config,
    ILogger<NotificationWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(config.GetConnectionString("FactoryMind"))) return;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<NotificationDelivery>().Deliver(token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
            catch (Exception e)
            {
                log.LogError("Notification delivery failed ({Type}). Retrying next tick.", e.GetType().Name);
            }
        } while (await timer.WaitForNextTickAsync(token));
    }
}
