using SocialOps.Api.Features.Conversations.Application.Services;

namespace SocialOps.Api.Features.OutboundMessages.Infrastructure;

// Resends replies that failed for a temporary reason and surfaces sends that were interrupted.
// Safe to run in several API instances: each message is claimed before it is sent.
public sealed class OutboundDeliveryWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<OutboundDeliveryWorker> logger) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(PollInterval);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await RunOnceAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown.
        }
    }

    private async Task RunOnceAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var delivery = scope.ServiceProvider.GetRequiredService<MessageDeliveryService>();

            await delivery.FailInterruptedAsync(stoppingToken);
            await delivery.RetryDueAsync(stoppingToken);
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            // An unhandled exception here would stop the whole API; the next tick tries again.
            logger.LogError(exception, "Outbound delivery run failed.");
        }
    }
}
