namespace Orders.Api;

/// <summary>Every few seconds, emails a confirmation for each newly paid order.</summary>
public class ConfirmationEmailJob(OrderStore store, ILogger<ConfirmationEmailJob> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                foreach (var orderId in await store.GetUnconfirmedAsync())
                {
                    await SendEmailAsync(orderId, stoppingToken);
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

    private async Task SendEmailAsync(int orderId, CancellationToken stoppingToken)
    {
        await Task.Delay(300, stoppingToken); // a typical email provider call
        await store.RecordEmailAsync(orderId);
        logger.LogInformation("Confirmation email sent for order {OrderId}", orderId);
    }
}
