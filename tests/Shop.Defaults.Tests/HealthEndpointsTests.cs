using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Shop.Defaults.Tests;

public class HealthEndpointsTests
{
    [Fact]
    public async Task Probes_ignore_dependencies_and_the_deep_check_is_private()
    {
        var (publicPort, managementPort) = (FreePort(), FreePort());
        var builder = WebApplication.CreateBuilder();
        builder.Configuration["ManagementPort"] = managementPort.ToString();
        builder.WebHost.UseUrls($"http://127.0.0.1:{publicPort}", $"http://127.0.0.1:{managementPort}");
        builder.Services.AddHealthChecks().AddCheck("redis", () => HealthCheckResult.Unhealthy());

        await using var app = builder.Build();
        app.UseShopHealthEndpoints();
        app.Run(_ => throw new InvalidOperationException("stands in for session code while Redis is down"));
        await app.StartAsync();

        using var http = new HttpClient();
        async Task<HttpStatusCode> Get(int port, string path, string? host = null)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{port}{path}");
            request.Headers.Host = host;
            using var response = await http.SendAsync(request);
            return response.StatusCode;
        }

        Assert.Equal(HttpStatusCode.OK, await Get(publicPort, "/health/live"));
        Assert.Equal(HttpStatusCode.OK, await Get(publicPort, "/health/ready"));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, await Get(managementPort, "/health/deep"));
        Assert.Equal(HttpStatusCode.OK, await Get(managementPort, "/metrics"));

        // Not handled on the public port, even with a fake Host header, so the request reaches the app.
        Assert.Equal(HttpStatusCode.InternalServerError, await Get(publicPort, "/health/deep"));
        Assert.Equal(HttpStatusCode.InternalServerError, await Get(publicPort, "/health/deep", $"127.0.0.1:{managementPort}"));
        Assert.Equal(HttpStatusCode.NotFound, await Get(publicPort, "/metrics"));
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
