using Azure.Extensions.AspNetCore.Configuration.Secrets;
using Azure.Identity;
using Azure.Security.KeyVault.Secrets;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.EnvironmentVariables;

namespace Shop.Defaults;

public static class KeyVaultConfiguration
{
    /// <summary>
    /// Loads secrets from the vault in KeyVault:Uri, or does nothing when it is not set.
    /// Final order, where the last one wins:
    /// appsettings.json, shared secrets, this service's secrets, environment variables.
    /// </summary>
    public static void AddKeyVaultSecrets(
        this ConfigurationManager configuration,
        string serviceName,
        Func<Uri, SecretClient>? createClient = null)
    {
        if (configuration["KeyVault:Uri"] is not { Length: > 0 } uri)
        {
            return;
        }

        createClient ??= vault => new SecretClient(vault, new DefaultAzureCredential());
        var client = createClient(new Uri(uri));

        var keyVault = new ConfigurationBuilder()
            .AddAzureKeyVault(client, new PrefixSecretManager("shared"))
            .AddAzureKeyVault(client, new PrefixSecretManager(serviceName))
            .Build();

        // Inserted as one finished block. ConfigurationManager reloads every source on each change,
        // so inserting the two providers one by one would read the vault several times.
        configuration.Sources.Insert(
            IndexOfEnvironmentVariables(configuration.Sources),
            new ChainedConfigurationSource { Configuration = keyVault });
    }

    // CreateBuilder also adds sources for DOTNET_ and ASPNETCORE_ variables. Those have a prefix.
    private static int IndexOfEnvironmentVariables(IList<IConfigurationSource> sources)
    {
        for (var i = 0; i < sources.Count; i++)
        {
            if (sources[i] is EnvironmentVariablesConfigurationSource { Prefix: null or "" })
            {
                return i;
            }
        }

        return sources.Count;
    }
}
