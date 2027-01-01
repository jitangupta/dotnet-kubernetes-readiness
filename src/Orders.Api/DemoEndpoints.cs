using Shop.Defaults;

namespace Orders.Api;

/// <summary>Read-only endpoints the demo scripts use to observe the app. A real service would not have these.</summary>
public static class DemoEndpoints
{
    public static void MapDemoEndpoints(this WebApplication app)
    {
        app.MapGet("/demo/currency", (IConfiguration config) => config["Store:Currency"]);

        // Shows where two dummy settings come from. The names are fixed, so no real secret can be read through this.
        var configuration = (IConfigurationRoot)app.Configuration;
        app.MapGet("/demo/secret", () => new[]
        {
            configuration.SourceOf("Demo:ApiKey"),
            configuration.SourceOf("Demo:Message"),
        });

        app.MapGet("/demo/emails/{product}", (string product, OrderStore store) => store.EmailCountsAsync(product));

        app.MapGet("/demo/memory", () => GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 1024 / 1024);
    }
}
