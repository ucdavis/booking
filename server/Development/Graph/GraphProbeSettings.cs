namespace Server.Development.Graph;

public sealed record GraphProbeSettings(
    string TenantId, string ClientId, string[] Scopes, string? Username, string ClientSecret, Uri RedirectUri)
{
    public override string ToString() => "Graph probe settings (credentials redacted)";

    public static GraphProbeSettings Read(IConfiguration configuration, bool hosted = false)
    {
        var secret = configuration["Azure:ClientSecret"];
        if (string.IsNullOrWhiteSpace(secret))
        {
            throw new GraphProbeConfigurationException("Configure Azure__ClientSecret before connecting the calendar.");
        }
        var redirect = configuration["Graph:RedirectUri"];
        if (!Uri.TryCreate(redirect, UriKind.Absolute, out var redirectUri) ||
            (hosted ? redirectUri.Scheme != Uri.UriSchemeHttps || redirectUri.IsLoopback
                : redirectUri.Scheme != Uri.UriSchemeHttp || redirectUri.Host != "localhost") ||
            !string.IsNullOrEmpty(redirectUri.UserInfo) || !string.IsNullOrEmpty(redirectUri.Query) ||
            !string.IsNullOrEmpty(redirectUri.Fragment) || redirectUri.AbsolutePath == "/")
        {
            throw new GraphProbeConfigurationException(
                hosted ? "Configure Graph__RedirectUri with the approved public HTTPS calendar callback, registered exactly as a Web redirect URI in Entra."
                : "Configure Graph__RedirectUri with an approved localhost HTTP callback, such as http://localhost:5000/auth/callback, registered exactly as a Web redirect URI in Entra. No default is assumed.");
        }

        // Reuse the application's existing Azure registration and credential.
        var tenantId = configuration["Azure:TenantId"];
        var clientId = configuration["Azure:ClientId"];
        if (!Guid.TryParse(tenantId, out var tenant) || !Guid.TryParse(clientId, out var client))
        {
            throw new GraphProbeConfigurationException("Configure Azure__TenantId and Azure__ClientId as GUIDs.");
        }

        var configuredScopes = (configuration["Graph:Scopes"] ?? "Calendars.ReadWrite")
            .Split([' ', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(scope => scope.StartsWith("https://graph.microsoft.com/", StringComparison.OrdinalIgnoreCase)
                ? scope["https://graph.microsoft.com/".Length..] : scope)
            .ToArray();
        string[] allowedScopes = ["Calendars.ReadWrite", "offline_access", "openid", "profile"];
        if (!configuredScopes.Contains("Calendars.ReadWrite", StringComparer.OrdinalIgnoreCase) ||
            configuredScopes.Any(scope => !allowedScopes.Contains(scope, StringComparer.OrdinalIgnoreCase)))
        {
            throw new GraphProbeConfigurationException(
                "Graph__Scopes must contain Calendars.ReadWrite and may include only MSAL's standard openid, profile, and offline_access scopes. User.Read, shared-calendar scopes, and .default are not supported.");
        }

        // MSAL adds its reserved identity/refresh scopes itself.
        string[] scopes = ["https://graph.microsoft.com/Calendars.ReadWrite"];
        return new(tenant.ToString(), client.ToString(), scopes, configuration["Graph:Username"]?.Trim(), secret, redirectUri);
    }
}

public sealed class GraphProbeConfigurationException(string message, bool reconnectAllowed = false) : Exception(message)
{
    public bool ReconnectAllowed { get; } = reconnectAllowed;
}
