using Microsoft.Identity.Client;
using Server.Services;

namespace Server.Development.Graph;

/// <summary>Client authentication is independent of delegated calendar access and token persistence.</summary>
public interface IGraphClientFactory
{
    Task<IConfidentialClientApplication> CreateAsync(GraphProbeSettings settings, CancellationToken cancellationToken);
}

/// <summary>Secret-based authentication today; replace this registration for future federated assertions.</summary>
public sealed class GraphClientFactory(ISecretsService secrets) : IGraphClientFactory
{
    public const string ClientSecretName = "azure-client-secret";

    public async Task<IConfidentialClientApplication> CreateAsync(
        GraphProbeSettings settings, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string secret;
        try
        {
            // Read the latest version for each operation so rotation needs no app deployment.
            secret = await secrets.GetSecretAsync(ClientSecretName, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception)
        {
            throw new GraphProbeConfigurationException(
                "Could not read azure-client-secret from Key Vault. Check Azure__KeyVaultUrl, the secret's existence, and vault permissions.");
        }

        if (string.IsNullOrWhiteSpace(secret))
            throw new GraphProbeConfigurationException("Store a nonempty Entra client secret value in Key Vault as azure-client-secret before connecting the calendar.");

        return ConfidentialClientApplicationBuilder.Create(settings.ClientId)
            .WithClientSecret(secret)
            .WithRedirectUri(settings.RedirectUri.AbsoluteUri)
            .WithAuthority($"https://login.microsoftonline.com/{settings.TenantId}")
            .Build();
    }
}
