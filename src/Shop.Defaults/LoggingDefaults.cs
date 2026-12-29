using System.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Shop.Defaults;

public static class LoggingDefaults
{
    /// <summary>
    /// Writes one JSON object per line to the console. Every line logged during a request carries the
    /// W3C trace ID, and HttpClient passes that ID on to the next service without any extra code.
    /// </summary>
    public static void AddShopLogging(this WebApplicationBuilder builder)
    {
        builder.Services.AddProblemDetails();
        builder.Logging.ClearProviders();
        builder.Logging.AddJsonConsole(options =>
        {
            options.IncludeScopes = true; // the trace ID is in the scopes
            options.UseUtcTimestamp = true;
            options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
        });
    }

    /// <summary>
    /// Returns the trace ID to the caller, on errors too, so a support ticket can quote it.
    /// </summary>
    public static void UseTraceIdHeader(this WebApplication app)
    {
        app.Use((http, next) =>
        {
            http.Response.OnStarting(() =>
            {
                http.Response.Headers["X-Trace-Id"] = Activity.Current?.TraceId.ToString();
                return Task.CompletedTask;
            });
            return next(http);
        });
        app.UseExceptionHandler();
    }
}
