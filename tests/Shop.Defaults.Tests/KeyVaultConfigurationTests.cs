using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;

namespace Shop.Defaults.Tests;

public class KeyVaultConfigurationTests
{
    private static readonly HostingEnvironment Production = new() { EnvironmentName = Environments.Production };
    private static readonly HostingEnvironment Development = new() { EnvironmentName = Environments.Development };

    private static ConfigurationManager Configuration()
    {
        var configuration = new ConfigurationManager();
        configuration.AddInMemoryCollection(new Dictionary<string, string?> // stands in for appsettings.json
        {
            ["KeyVault:Uri"] = "https://fake.vault.azure.net/",
            ["Store:Currency"] = "from-json",
        });
        configuration.AddEnvironmentVariables();
        return configuration;
    }

    [Fact]
    public void Shared_and_service_secrets_are_loaded_and_other_services_are_not()
    {
        var vault = new FakeVault(new()
        {
            ["shared--ConnectionStrings--Shop"] = "shared-db",
            ["orders-api--Smtp--Password"] = "orders-smtp",
            ["payments-api--Provider--ApiKey"] = "payments-only",
        });
        var configuration = Configuration();

        configuration.AddKeyVaultSecrets("orders-api", Production, _ => vault);

        Assert.Equal("shared-db", configuration["ConnectionStrings:Shop"]);
        Assert.Equal("orders-smtp", configuration["Smtp:Password"]);
        Assert.Null(configuration["Provider:ApiKey"]);
        Assert.Equal(["orders-api--Smtp--Password", "shared--ConnectionStrings--Shop"], vault.Read.Order());
    }

    [Fact]
    public void Service_secret_overrides_shared_secret()
    {
        var configuration = Configuration();

        configuration.AddKeyVaultSecrets("orders-api", Production, _ => new FakeVault(new()
        {
            ["orders-api--ConnectionStrings--Shop"] = "orders-db",
            ["shared--ConnectionStrings--Shop"] = "shared-db",
        }));

        Assert.Equal("orders-db", configuration["ConnectionStrings:Shop"]);
    }

    [Fact]
    public void Vault_overrides_appsettings()
    {
        var configuration = Configuration();

        configuration.AddKeyVaultSecrets("orders-api", Production, _ => new FakeVault(new()
        {
            ["shared--Store--Currency"] = "from-vault",
        }));

        Assert.Equal("from-vault", configuration["Store:Currency"]);
    }

    [Fact]
    public void Vault_overrides_environment_variables()
    {
        Environment.SetEnvironmentVariable("VaultWins__Value", "from-environment");
        try
        {
            var configuration = Configuration();

            configuration.AddKeyVaultSecrets("orders-api", Production, _ => new FakeVault(new()
            {
                ["shared--VaultWins--Value"] = "from-vault",
            }));

            Assert.Equal("from-vault", configuration["VaultWins:Value"]);
        }
        finally
        {
            Environment.SetEnvironmentVariable("VaultWins__Value", null);
        }
    }

    [Fact]
    public void The_source_of_a_setting_is_reported()
    {
        Environment.SetEnvironmentVariable("SourceTest__FromEnvironment", "environment-value");
        try
        {
            var configuration = Configuration();

            configuration.AddKeyVaultSecrets("orders-api", Production, _ => new FakeVault(new()
            {
                ["shared--SourceTest--FromVault"] = "vault-value",
                ["payments-api--SourceTest--Other"] = "not-for-orders",
            }));

            var root = (IConfigurationRoot)configuration;
            Assert.Equal(new("SourceTest:FromVault", "vault-value", "Key Vault"), root.SourceOf("SourceTest:FromVault"));
            Assert.Equal(new("SourceTest:FromEnvironment", "environment-value", "environment variable"),
                root.SourceOf("SourceTest:FromEnvironment"));
            Assert.Equal(new("SourceTest:Other", null, "not set"), root.SourceOf("SourceTest:Other"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("SourceTest__FromEnvironment", null);
        }
    }

    [Fact]
    public void Vault_is_not_used_in_development()
    {
        var configuration = Configuration();

        configuration.AddKeyVaultSecrets(
            "orders-api", Development, _ => throw new InvalidOperationException("should not connect"));

        Assert.Equal("from-json", configuration["Store:Currency"]);
    }

    [Fact]
    public void Nothing_happens_without_a_vault_uri()
    {
        var configuration = new ConfigurationManager();
        var sources = configuration.Sources.Count;

        configuration.AddKeyVaultSecrets("orders-api", Production, _ => throw new InvalidOperationException("should not connect"));

        Assert.Equal(sources, configuration.Sources.Count);
    }
}
