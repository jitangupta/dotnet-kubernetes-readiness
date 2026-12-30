using Azure.Extensions.AspNetCore.Configuration.Secrets;
using Azure.Identity;
using Azure.Security.KeyVault.Secrets;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace Shop.Defaults;

public static class KeyVaultConfiguration
{
    /// <summary>
    /// Loads secrets from the vault in KeyVault:Uri. Does nothing in Development or when the URI is not set.
    /// Call this after every other source has been added. Final order, where the last one wins:
    /// files, environment variables, shared secrets, this service's secrets.
    /// </summary>
    public static void AddKeyVaultSecrets(
        this ConfigurationManager configuration,
        string serviceName,
        IHostEnvironment environment,
        Func<Uri, SecretClient>? createClient = null)
    {
        if (environment.IsDevelopment() || configuration["KeyVault:Uri"] is not { Length: > 0 } uri)
        {
            return;
        }

        createClient ??= vault => new SecretClient(vault, new DefaultAzureCredential());
        var client = createClient(new Uri(uri));

        configuration
            .AddAzureKeyVault(client, new PrefixSecretManager("shared"))
            .AddAzureKeyVault(client, new PrefixSecretManager(serviceName));
    }
}
