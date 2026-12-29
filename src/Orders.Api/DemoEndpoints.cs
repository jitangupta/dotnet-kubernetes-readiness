namespace Orders.Api;

/// <summary>Read-only endpoints the demo scripts use to observe the app. A real service would not have these.</summary>
public static class DemoEndpoints
{
    public static void MapDemoEndpoints(this WebApplication app)
    {
        app.MapGet("/demo/currency", (IConfiguration config) => config["Store:Currency"]);

        app.MapGet("/demo/emails/{product}", (string product, OrderStore store) => store.EmailCountsAsync(product));

        app.MapGet("/demo/memory", () => GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 1024 / 1024);
    }
}
