using Azure.Core;
using Azure.Identity;
using Azure.Security.KeyVault.Secrets;

namespace Server.Services;

public interface ISecretsService
{
    Task<string> GetSecretAsync(string secretName, CancellationToken cancellationToken = default);
    Task SetSecretAsync(string secretName, string value, CancellationToken cancellationToken = default);
}

public sealed class SecretsService : ISecretsService
{
    private readonly Lazy<SecretClient> _client;

    public SecretsService(SecretClient client) : this(() => client) { }

    public SecretsService(Func<SecretClient> createClient)
    {
        _client = new Lazy<SecretClient>(createClient);
    }

    public async Task<string> GetSecretAsync(string secretName, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(secretName);

        var secret = await _client.Value.GetSecretAsync(secretName, cancellationToken: cancellationToken);
        return secret.Value.Value;
    }

    public async Task SetSecretAsync(string secretName, string value, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(secretName);
        ArgumentException.ThrowIfNullOrEmpty(value);

        await _client.Value.SetSecretAsync(secretName, value, cancellationToken);
    }
}

public static class SecretsServiceCollectionExtensions
{
    public static IServiceCollection AddSecretsService(this IServiceCollection services, IConfiguration configuration,
        bool hosted = false)
    {
        // Vault access is independent of the calendar's application credentials.
        services.AddSingleton<TokenCredential>(_ => hosted
            ? new ManagedIdentityCredential()
            : new DefaultAzureCredential());
        // Defer configuration validation and client creation until secrets are needed.
        services.AddSingleton<SecretClient>(provider =>
        {
            var vaultUrl = configuration["Azure:KeyVaultUrl"];
            if (!Uri.TryCreate(vaultUrl, UriKind.Absolute, out var vaultUri) || vaultUri.Scheme != Uri.UriSchemeHttps)
            {
                throw new InvalidOperationException("Configure Azure:KeyVaultUrl with an HTTPS Key Vault URL before using the secrets service.");
            }

            return new SecretClient(vaultUri, provider.GetRequiredService<TokenCredential>());
        });
        services.AddSingleton<ISecretsService>(provider => new SecretsService(() => provider.GetRequiredService<SecretClient>()));
        return services;
    }
}
