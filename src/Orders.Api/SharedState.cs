using Microsoft.AspNetCore.DataProtection;
using StackExchange.Redis;

namespace Orders.Api;

public static class SharedState
{
    /// <summary>
    /// Moves everything a pod used to remember by itself into Redis: the session (the cart) and the
    /// Data Protection keys that encrypt the login cookie.
    /// </summary>
    public static void AddSharedState(this WebApplicationBuilder builder)
    {
        var options = ConfigurationOptions.Parse(builder.Configuration["Redis:ConnectionString"]!);
        options.AbortOnConnectFail = false; // start anyway and reconnect when Redis is back
        var redis = ConnectionMultiplexer.Connect(options);

        builder.Services.AddSingleton<IConnectionMultiplexer>(redis);
        builder.Services.AddStackExchangeRedisCache(cache =>
            cache.ConnectionMultiplexerFactory = () => Task.FromResult<IConnectionMultiplexer>(redis));
        builder.Services.AddSession();

        // In production, also encrypt the keys with ProtectKeysWithAzureKeyVault, and turn on Redis
        // persistence. Losing these keys logs every user out.
        builder.Services.AddDataProtection()
            .SetApplicationName("orders-api")
            .PersistKeysToStackExchangeRedis(redis, "orders-api:data-protection-keys");
    }
}
