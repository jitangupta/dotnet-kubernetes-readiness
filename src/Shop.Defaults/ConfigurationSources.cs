using Azure.Extensions.AspNetCore.Configuration.Secrets;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.EnvironmentVariables;
using Microsoft.Extensions.Configuration.Json;

namespace Shop.Defaults;

public record SettingSource(string Setting, string? Value, string Source);

public static class ConfigurationSources
{
    /// <summary>
    /// The value of one setting and the source it came from. The last source that has it wins.
    /// It returns the value, so never use it for a real secret.
    /// </summary>
    public static SettingSource SourceOf(this IConfigurationRoot configuration, string key)
    {
        var winner = configuration.Providers.LastOrDefault(provider => provider.TryGet(key, out _));
        return new SettingSource(key, configuration[key], NameOf(winner));
    }

    private static string NameOf(IConfigurationProvider? provider) => provider switch
    {
        null => "not set",
        JsonConfigurationProvider json => json.Source.Path ?? "JSON file",
        EnvironmentVariablesConfigurationProvider => "environment variable",
        AzureKeyVaultConfigurationProvider => "Key Vault",
        _ => provider.GetType().Name,
    };
}
