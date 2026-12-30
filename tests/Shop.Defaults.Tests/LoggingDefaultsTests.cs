using System.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;

namespace Shop.Defaults.Tests;

public class LoggingDefaultsTests
{
    [Fact]
    public async Task Logs_go_to_the_console_by_default()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration["LogFilePath"] = "not-used.log";
        builder.AddShopLogging();
        await using var app = builder.Build();

        Assert.IsType<ConsoleLoggerProvider>(Assert.Single(app.Services.GetServices<ILoggerProvider>()));
    }

    [Fact]
    public void Startup_fails_when_the_output_is_file_without_a_path()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration["LogOutput"] = "File";

        Assert.Throws<InvalidOperationException>(builder.AddShopLogging);
    }

    [Fact]
    public void Startup_fails_when_the_output_is_unknown()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration["LogOutput"] = "Fil";

        Assert.Throws<InvalidOperationException>(builder.AddShopLogging);
    }

    [Fact]
    public async Task Logs_go_to_a_file_with_the_trace_id_when_the_output_is_file()
    {
        var folder = Directory.CreateTempSubdirectory("shop-logs");
        try
        {
            var builder = WebApplication.CreateBuilder();
            builder.Configuration["LogOutput"] = "File";
            builder.Configuration["LogFilePath"] = Path.Combine(folder.FullName, "test-.log");
            builder.Configuration["Logging:LogLevel:Noisy"] = "Warning";
            builder.AddShopLogging();

            using var activity = new Activity("request").Start();
            await using (var app = builder.Build())
            {
                var loggers = app.Services.GetRequiredService<ILoggerFactory>();
                loggers.CreateLogger("Orders").LogInformation("Order {OrderId} paid", 42);
                loggers.CreateLogger("Noisy").LogInformation("filtered out");
            }

            var log = await File.ReadAllTextAsync(Assert.Single(folder.GetFiles()).FullName);
            Assert.Contains("\"OrderId\":42", log);
            Assert.Contains(activity.TraceId.ToString(), log);
            Assert.DoesNotContain("filtered out", log);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
