using Microsoft.AspNetCore.Authentication.Cookies;
using Orders.Api;
using Shop.Defaults;

var builder = WebApplication.CreateBuilder(args);

// Added years ago "to be safe". CreateBuilder already loads this file.
// The last source wins: files, then environment variables, then Key Vault.
builder.Configuration
    .AddJsonFile("appsettings.json", optional: false)
    .AddJsonFile($"appsettings.{builder.Environment.EnvironmentName}.json", optional: true)
    .AddEnvironmentVariables();

builder.Configuration.AddKeyVaultSecrets("orders-api", builder.Environment);

builder.AddShopLogging();

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options => options.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    });
builder.Services.AddAuthorization();

builder.AddSharedState();

builder.Services.AddHttpClient<PaymentsClient>(client =>
        client.BaseAddress = new Uri(builder.Configuration["Payments:BaseUrl"]!))
    // Shorter than the preStop sleep in k8s/, so no request reuses a connection to a pod that is
    // about to stop. It also spreads traffic to new pods sooner.
    .UseSocketsHttpHandler((handler, _) => handler.PooledConnectionLifetime = TimeSpan.FromSeconds(5));

builder.Services.AddSingleton<OrderStore>();
builder.Services.AddHostedService<ConfirmationEmailJob>();

builder.Services.AddHealthChecks()
    .AddCheck<SqlHealthCheck>("sql", timeout: TimeSpan.FromSeconds(3))
    .AddCheck<RedisHealthCheck>("redis", timeout: TimeSpan.FromSeconds(3))
    .AddCheck<PaymentsHealthCheck>("payments-api", timeout: TimeSpan.FromSeconds(3));

var app = builder.Build();

app.UseTraceIdHeader();

app.UseAuthentication();
app.UseAuthorization();
app.UseSession();

app.MapShopHealthEndpoints();

app.MapOrderEndpoints();
app.MapDemoEndpoints();

app.Run();
