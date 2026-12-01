using Microsoft.Identity.Client;

namespace Server.Development.Graph;

/// <summary>Client authentication is independent of delegated calendar access and token persistence.</summary>
public interface IGraphClientFactory
{
    Task<IConfidentialClientApplication> CreateAsync(GraphProbeSettings settings, CancellationToken cancellationToken);
}

/// <summary>Secret-based authentication today; replace this registration for future federated assertions.</summary>
public sealed class GraphClientFactory : IGraphClientFactory
{
    public Task<IConfidentialClientApplication> CreateAsync(
        GraphProbeSettings settings, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var secret = settings.ClientSecret;
        if (string.IsNullOrWhiteSpace(secret))
            throw new GraphProbeConfigurationException("Azure__ClientSecret is empty. Configure a nonempty secret value before connecting the calendar.");

        return Task.FromResult(ConfidentialClientApplicationBuilder.Create(settings.ClientId)
            .WithClientSecret(secret)
            .WithRedirectUri(settings.RedirectUri.AbsoluteUri)
            .WithAuthority($"https://login.microsoftonline.com/{settings.TenantId}")
            .Build());
    }
}
