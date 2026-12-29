using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace Orders.Api;

public record LoginRequest(string UserName);
public record CartItem(string Product);
public record CreateOrder(string Product, decimal Amount);

public static class OrderEndpoints
{
    public static void MapOrderEndpoints(this WebApplication app)
    {
        // Demo login: no password, because the audit is about the cookie and not about identity.
        app.MapPost("/login", async (LoginRequest request, HttpContext http) =>
        {
            var identity = new ClaimsIdentity(
                [new Claim(ClaimTypes.Name, request.UserName)],
                CookieAuthenticationDefaults.AuthenticationScheme);
            await http.SignInAsync(new ClaimsPrincipal(identity));
            return Results.Ok();
        });

        app.MapGet("/me", (HttpContext http) => http.User.Identity!.Name).RequireAuthorization();

        app.MapPost("/cart", (CartItem item, HttpContext http) =>
        {
            http.Session.SetString("cart", item.Product);
            return Results.Ok();
        });

        app.MapGet("/cart", (HttpContext http) =>
            http.Session.GetString("cart") is { } product ? Results.Ok(product) : Results.NotFound());

        app.MapPost("/orders", async (
            CreateOrder request, OrderStore store, PaymentsClient payments, ILoggerFactory loggers) =>
        {
            var logger = loggers.CreateLogger("Orders");
            var orderId = await store.CreateAsync(request.Product, request.Amount);
            logger.LogInformation("Order {OrderId} created", orderId);

            await payments.PayAsync(orderId, request.Amount);
            await store.MarkPaidAsync(orderId);
            logger.LogInformation("Order {OrderId} paid", orderId);

            return Results.Ok(new { orderId });
        });
    }
}
