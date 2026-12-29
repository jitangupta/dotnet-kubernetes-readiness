using Dapper;
using Microsoft.Data.SqlClient;
using Shop.Defaults;

var builder = WebApplication.CreateBuilder(args);

builder.Configuration.AddKeyVaultSecrets("payments-api");

builder.AddShopLogging();

builder.Services.AddHealthChecks()
    .AddCheck<SqlHealthCheck>("sql", timeout: TimeSpan.FromSeconds(3));

var app = builder.Build();

app.UseTraceIdHeader();

app.MapShopHealthEndpoints();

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
