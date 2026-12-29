using Dapper;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Data.SqlClient;
using Orders.Api;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// Added years ago "to be safe". CreateBuilder already loads this file.
builder.Configuration.AddJsonFile("appsettings.json", optional: false);

builder.Host.UseSerilog((_, logger) => logger
    .MinimumLevel.Information()
    .WriteTo.File("logs/orders-api.log", rollingInterval: RollingInterval.Day));

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options => options.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    });
builder.Services.AddAuthorization();

builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession();

builder.Services.AddHttpClient<PaymentsClient>(client =>
    client.BaseAddress = new Uri(builder.Configuration["Payments:BaseUrl"]!));

builder.Services.AddSingleton<OrderStore>();
builder.Services.AddHostedService<ConfirmationEmailJob>();

var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();
app.UseSession();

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

app.MapOrderEndpoints();
app.MapDemoEndpoints();

app.Run();
