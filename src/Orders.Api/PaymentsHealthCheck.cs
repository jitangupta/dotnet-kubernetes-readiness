using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Orders.Api;

public class PaymentsHealthCheck(PaymentsClient payments) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default) =>
        await payments.IsAliveAsync(cancellationToken) ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy();
}
