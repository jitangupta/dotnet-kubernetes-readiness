using Azure;
using Azure.Security.KeyVault.Secrets;

namespace Shop.Defaults.Tests;

/// <summary>An in-memory vault. The real Azure configuration provider reads from it.</summary>
public class FakeVault(Dictionary<string, string> secrets) : SecretClient
{
    public List<string> Read { get; } = [];

    public override Pageable<SecretProperties> GetPropertiesOfSecrets(CancellationToken cancellationToken = default) =>
        Pageable<SecretProperties>.FromPages([Page<SecretProperties>.FromValues(
            [.. secrets.Keys.Select(Properties)], null, null!)]);

    public override Task<Response<KeyVaultSecret>> GetSecretAsync(
        string name, string? version, SecretContentType? outContentType, CancellationToken cancellationToken = default)
    {
        lock (Read) { Read.Add(name); }
        return Task.FromResult(Response.FromValue(
            SecretModelFactory.KeyVaultSecret(Properties(name), secrets[name]), null!));
    }

    private static SecretProperties Properties(string name)
    {
        var properties = SecretModelFactory.SecretProperties(
            id: new Uri($"https://fake.vault.azure.net/secrets/{name}"), name: name);
        properties.Enabled = true;
        return properties;
    }
}
