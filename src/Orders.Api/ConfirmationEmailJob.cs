namespace Orders.Api;

/// <summary>
/// Every few seconds, emails a confirmation for each newly paid order. Runs in every pod: each order is
/// claimed by one of them. A crash between sending and saving can still send one email twice, so pass the
/// order ID to the email provider as an idempotency key if it supports one.
/// </summary>
public class ConfirmationEmailJob(OrderStore store, ILogger<ConfirmationEmailJob> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                while (!stoppingToken.IsCancellationRequested
                       && await store.ClaimNextUnconfirmedAsync() is { } orderId)
                {
                    await SendEmailAsync(orderId);
                    await store.MarkConfirmedAsync(orderId);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Confirmation email run failed");
            }

            await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
        }
    }

    // Takes no cancellation token: once an order is claimed, finish it, even during shutdown.
    private async Task SendEmailAsync(int orderId)
    {
        await Task.Delay(300); // a typical email provider call
        await store.RecordEmailAsync(orderId);
        logger.LogInformation("Confirmation email sent for order {OrderId}", orderId);
    }
}
