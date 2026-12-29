using Azure.Extensions.AspNetCore.Configuration.Secrets;
using Azure.Security.KeyVault.Secrets;
using Microsoft.Extensions.Configuration;

namespace Shop.Defaults;

/// <summary>
/// Loads only the secrets that start with one prefix, and removes it from the setting name.
/// With the prefix "shared", the secret "shared--ConnectionStrings--Shop" becomes "ConnectionStrings:Shop".
/// This is for tidiness, not security: the app's identity can still read the whole vault.
/// </summary>
public class PrefixSecretManager(string prefix) : KeyVaultSecretManager
{
    private readonly string _prefix = prefix + "--";

    public override bool Load(SecretProperties secret) =>
        secret.Name.StartsWith(_prefix, StringComparison.OrdinalIgnoreCase);

    public override string GetKey(KeyVaultSecret secret) =>
        secret.Name[_prefix.Length..].Replace("--", ConfigurationPath.KeyDelimiter);
}
