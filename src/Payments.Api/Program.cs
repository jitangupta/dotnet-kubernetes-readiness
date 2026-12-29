using Dapper;
using Microsoft.Data.SqlClient;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// Added years ago "to be safe". CreateBuilder already loads this file.
builder.Configuration.AddJsonFile("appsettings.json", optional: false);

builder.Host.UseSerilog((_, logger) => logger
    .MinimumLevel.Information()
    .WriteTo.File("logs/payments-api.log", rollingInterval: RollingInterval.Day));

var app = builder.Build();

app.MapGet("/health", async (IConfiguration config) =>
{
    try
    {
        await using var connection = new SqlConnection(config.GetConnectionString("Shop"));
        await connection.ExecuteScalarAsync<int>("SELECT 1");
        return Results.Ok("Healthy");
    }
    catch (Exception ex)
    {
        return Results.Text($"Unhealthy: {ex.Message}", statusCode: 503);
    }
});

app.MapPost("/payments", async (PaymentRequest request, IConfiguration config, ILogger<Program> logger) =>
{
    // Stands in for the call to a card provider.
    await Task.Delay(config.GetValue<int>("Payments:ProviderDelayMs"));

    await using var db = new SqlConnection(config.GetConnectionString("Shop"));
    await db.ExecuteAsync("INSERT INTO Payments (OrderId, Amount) VALUES (@OrderId, @Amount)", request);
    logger.LogInformation("Payment taken for order {OrderId}", request.OrderId);
    return Results.Ok();
});

app.Run();

public record PaymentRequest(int OrderId, decimal Amount);
