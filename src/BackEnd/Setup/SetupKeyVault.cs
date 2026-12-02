using Azure.Identity;
using Azure.Security.KeyVault.Secrets;
using Azure.Extensions.AspNetCore.Configuration.Secrets;

namespace YoFi.V3.BackEnd.Setup;

public static class __SetupAzureKeyVault
{
    /// <summary>
    /// Setup azure key vault as a config source, if configured
    /// </summary>
    /// <remarks>
    /// Reads secrets from a shared Key Vault, filtering by a prefix derived from
    /// the JWT Audience (e.g., "ListsWebApp.UAT" → prefix "ListsWebApp-UAT--").
    /// Uses ManagedIdentityCredential for authentication in Azure.
    /// This code path is only active when the KeyVaultEndpoint env var is set
    /// (i.e., in production Azure environments).
    /// </remarks>
    /// <param name="config"></param>
    /// <param name="logger"></param>
    /// <returns></returns>
    public static ConfigurationManager SetupAzureKeyVault(this ConfigurationManager config, ILogger logger)
    {
        var keyVaultEndpoint = config["KeyVaultEndpoint"];
        if (null != keyVaultEndpoint)
        {
            try
            {
                var audience = config["Jwt:Audience"]
                    ?? throw new InvalidOperationException("Jwt:Audience must be configured to use Key Vault prefix filtering");

                var prefix = audience.Replace('.', '-') + "--";
                logger.LogKeyVaultPrefix(prefix);

                config.AddAzureKeyVault(
                    new Uri(keyVaultEndpoint),
                    new ManagedIdentityCredential(ManagedIdentityId.SystemAssigned),
                    new PrefixKeyVaultSecretManager(prefix));
                logger.LogOkKeyVault();
            }
            catch (Exception ex)
            {
                logger.LogKeyVaultFailed(ex);
            }
        }
        return config;
    }
}

/// <summary>
/// Filters Key Vault secrets by prefix and strips the prefix when mapping to
/// .NET configuration keys. Secrets in the vault use "--" as section separator,
/// which is mapped to ":" (the standard .NET config key delimiter).
/// </summary>
/// <remarks>
/// For example, with prefix "ListsWebApp-UAT--":
///   KV secret "ListsWebApp-UAT--Jwt--Key" → config key "Jwt:Key"
///   KV secret "ListsWebApp-UAT--User--0--Password" → config key "User:0:Password"
///   KV secret "OtherApp--SomeKey" → skipped (wrong prefix)
/// </remarks>
internal class PrefixKeyVaultSecretManager(string prefix) : KeyVaultSecretManager
{
    private readonly string _prefix = prefix;

    public override bool Load(SecretProperties properties)
    {
        return properties.Name.StartsWith(_prefix, StringComparison.OrdinalIgnoreCase);
    }

    public override string GetKey(KeyVaultSecret secret)
    {
        return secret.Name[_prefix.Length..].Replace("--", ConfigurationPath.KeyDelimiter);
    }
}
