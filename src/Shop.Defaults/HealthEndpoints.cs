using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Prometheus;

namespace Shop.Defaults;

public static class HealthEndpoints
{
    /// <summary>
    /// Registers the SQL check and publishes every registered check as the Prometheus metric
    /// aspnetcore_healthcheck_status: 1 is healthy, 0.5 is degraded, 0 is unhealthy.
    /// </summary>
    public static IHealthChecksBuilder AddShopHealthChecks(this WebApplicationBuilder builder)
    {
        builder.Services.Configure<HealthCheckPublisherOptions>(options => options.Period = TimeSpan.FromSeconds(30));

        return builder.Services.AddHealthChecks()
            .AddDependencyCheck<SqlHealthCheck>("sql")
            .ForwardToPrometheus();
    }

    public static IHealthChecksBuilder AddDependencyCheck<TCheck>(this IHealthChecksBuilder checks, string name)
        where TCheck : class, IHealthCheck =>
        checks.AddCheck<TCheck>(name, timeout: TimeSpan.FromSeconds(3));

    /// <summary>
    /// Call this before authentication and session. Those need Redis, and a Redis outage must not fail a probe.
    /// </summary>
    public static void UseShopHealthEndpoints(this WebApplication app)
    {
        // Kubernetes restarts the pod when this fails, so it checks nothing but the process itself.
        app.UseHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });

        // Kubernetes stops sending traffic when this fails. A shared dependency does not belong here:
        // it would take every pod out at once and turn a partial outage into a full one.
        app.UseHealthChecks("/health/ready", new HealthCheckOptions { Predicate = _ => false });

        // Only answered on the management port, which no Service exposes. This compares the port of the
        // connection. RequireHost would compare the Host header, which a caller can fake.
        var managementPort = app.Configuration.GetValue<int>("ManagementPort");
        app.UseHealthChecks("/health/deep", managementPort, new HealthCheckOptions { ResponseWriter = WriteEachDependency });
        app.UseMetricServer(managementPort);
    }

    private static Task WriteEachDependency(HttpContext http, HealthReport report) =>
        http.Response.WriteAsJsonAsync(
            report.Entries.ToDictionary(entry => entry.Key, entry => entry.Value.Status.ToString()));
}
