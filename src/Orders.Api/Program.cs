using Microsoft.AspNetCore.Authentication.Cookies;
using Orders.Api;
using Shop.Defaults;

var builder = WebApplication.CreateBuilder(args);

builder.Configuration.AddKeyVaultSecrets("orders-api");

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
    client.BaseAddress = new Uri(builder.Configuration["Payments:BaseUrl"]!));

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
