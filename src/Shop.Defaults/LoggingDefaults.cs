using System.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Debugging;
using Serilog.Extensions.Logging;
using Serilog.Formatting.Compact;

namespace Shop.Defaults;

public enum LogOutput { Console, File }

public static class LoggingDefaults
{
    /// <summary>
    /// Writes one JSON object per line: to the console by default, or to daily files when
    /// LogOutput is File. Files are for a VM. In a container they would be lost with the container.
    /// Every line logged during a request carries the W3C trace ID, and HttpClient passes that ID on to
    /// the next service without any extra code.
    /// </summary>
    public static void AddShopLogging(this WebApplicationBuilder builder)
    {
        builder.Services.AddProblemDetails();
        builder.Logging.ClearProviders();

        if (builder.Configuration.GetValue<LogOutput>("LogOutput") == LogOutput.File)
        {
            if (builder.Configuration["LogFilePath"] is not { Length: > 0 } path)
            {
                throw new InvalidOperationException("LogOutput is File, but LogFilePath is empty.");
            }

            // Without this, Serilog says nothing when it cannot write to the file.
            SelfLog.Enable(Console.Error);
            // Not AddSerilog(), because that ignores Logging:LogLevel and writes every debug line.
            builder.Services.AddSingleton<ILoggerProvider>(_ => new SerilogLoggerProvider(
                new LoggerConfiguration()
                    .MinimumLevel.Verbose()
                    .WriteTo.File(new CompactJsonFormatter(), path, rollingInterval: RollingInterval.Day)
                    .CreateLogger(),
                dispose: true));
            return;
        }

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
