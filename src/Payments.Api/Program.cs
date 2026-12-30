using Dapper;
using Microsoft.Data.SqlClient;
using Shop.Defaults;

var builder = WebApplication.CreateBuilder(args);

// Added years ago "to be safe". CreateBuilder already loads this file.
// The last source wins: files, then environment variables, then Key Vault.
builder.Configuration
    .AddJsonFile("appsettings.json", optional: false)
    .AddJsonFile($"appsettings.{builder.Environment.EnvironmentName}.json", optional: true)
    .AddEnvironmentVariables();

builder.Configuration.AddKeyVaultSecrets("payments-api", builder.Environment);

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
