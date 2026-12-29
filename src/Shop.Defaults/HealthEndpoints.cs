using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Shop.Defaults;

public static class HealthEndpoints
{
    public static void MapShopHealthEndpoints(this WebApplication app)
    {
        // Kubernetes restarts the pod when this fails, so it checks nothing but the process itself.
        app.MapHealthChecks("/health/live", new() { Predicate = _ => false });

        // Kubernetes stops sending traffic when this fails. A shared dependency does not belong here:
        // it would take every pod out at once and turn a partial outage into a full one.
        app.MapHealthChecks("/health/ready", new() { Predicate = _ => false });

        // For dashboards and alerts, never for a probe. Keep it off the public ingress.
        app.MapHealthChecks("/health/deep", new() { ResponseWriter = WriteEachDependency });
    }

    private static Task WriteEachDependency(HttpContext http, HealthReport report) =>
        http.Response.WriteAsJsonAsync(
            report.Entries.ToDictionary(entry => entry.Key, entry => entry.Value.Status.ToString()));
}
