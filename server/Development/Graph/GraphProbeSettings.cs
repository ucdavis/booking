namespace Server.Development.Graph;

public sealed record GraphProbeSettings(
    string TenantId, string ClientId, string[] Scopes, Uri RedirectUri)
{
    public override string ToString() => "Graph settings (credentials redacted)";

    public static GraphProbeSettings Read(IConfiguration configuration, bool hosted = false)
    {
        var errors = new List<string>();
        var redirect = configuration["Graph:RedirectUri"];
        if (!Uri.TryCreate(redirect, UriKind.Absolute, out var redirectUri) ||
            (hosted ? redirectUri.Scheme != Uri.UriSchemeHttps || redirectUri.IsLoopback
                : redirectUri.Scheme != Uri.UriSchemeHttp || redirectUri.Host != "localhost") ||
            !string.IsNullOrEmpty(redirectUri.UserInfo) || !string.IsNullOrEmpty(redirectUri.Query) ||
            !string.IsNullOrEmpty(redirectUri.Fragment) || redirectUri.AbsolutePath == "/")
        {
            errors.Add(
                hosted ? "Configure Graph__RedirectUri with the approved public HTTPS calendar callback, registered exactly as a Web redirect URI in Entra."
                : "Configure Graph__RedirectUri with an approved localhost HTTP callback, such as http://localhost:5173/api/development-graph/callback, registered exactly as a Web redirect URI in Entra. No default is assumed.");
        }

        // Reuse Booking's login registration, never the deployment identity.
        var tenantId = configuration["Auth:TenantId"];
        var clientId = configuration["Auth:ClientId"];
        if (!Guid.TryParse(tenantId, out var tenant))
        {
            errors.Add("Configure Auth__TenantId as a GUID.");
        }
        if (!Guid.TryParse(clientId, out var client))
        {
            errors.Add("Configure Auth__ClientId as a GUID.");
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
            errors.Add(
                "Graph__Scopes must contain Calendars.ReadWrite and may include only MSAL's standard openid, profile, and offline_access scopes. User.Read, shared-calendar scopes, and .default are not supported.");
        }

        if (errors.Count > 0)
            throw new GraphProbeConfigurationException(string.Join(" ", errors));

        // MSAL adds its reserved identity/refresh scopes itself.
        string[] scopes = ["https://graph.microsoft.com/Calendars.ReadWrite"];
        return new(tenant.ToString(), client.ToString(), scopes, redirectUri!);
    }
}

public sealed class GraphProbeConfigurationException(string message, bool reconnectAllowed = false) : Exception(message)
{
    public bool ReconnectAllowed { get; } = reconnectAllowed;
}
