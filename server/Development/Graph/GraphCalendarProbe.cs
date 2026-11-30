using System.Diagnostics;
using System.Security.Cryptography;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Identity.Client;
using Microsoft.Identity.Client.Extensions.Msal;

namespace Server.Development.Graph;

/// <summary>A manually invoked, local-only diagnostic. Does not participate in Booking login.</summary>
public static class GraphCalendarProbe
{
    public static async Task<int> RunAsync(IConfiguration configuration, IHostEnvironment environment, TextWriter output,
        IGraphClientFactory clientFactory)
    {
        if (!environment.IsDevelopment())
        {
            await output.WriteLineAsync("The Graph calendar probe is available only in Development.");
            return 1;
        }

        using var cancellation = new CancellationTokenSource(TimeSpan.FromMinutes(10));
        ConsoleCancelEventHandler cancel = (_, e) => { e.Cancel = true; cancellation.Cancel(); };
        Console.CancelKeyPress += cancel;
        try
        {
            var settings = GraphProbeSettings.Read(configuration);
            using var session = await GraphMsalSession.OpenAsync(settings, environment, clientFactory, cancellation.Token);
            var token = await AcquireTokenAsync(session, settings, environment, clientFactory, output, cancellation.Token);
            using var handler = new HttpClientHandler { AllowAutoRedirect = false };
            using var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(60) };
            return await CheckCalendarAsync(http, token.AccessToken, output, cancellation.Token);
        }
        catch (GraphProbeConfigurationException ex)
        {
            // Only our local validation messages are included; never dump authentication exceptions.
            await output.WriteLineAsync(ex.Message);
        }
        catch (MsalCachePersistenceException)
        {
            await output.WriteLineAsync("Local token cache unavailable. Check filesystem permissions for server/.graph-token-cache.");
        }
        catch (MsalException ex)
        {
            await output.WriteLineAsync($"Authentication failed ({ex.ErrorCode}; correlation {ex.CorrelationId}). " +
                "Verify tenant/client credentials, the registered Web redirect URI, delegated consent, and Conditional Access policy. " +
                "AADSTS65001/consent_required needs consent; AADSTS50011 indicates a redirect URI mismatch. " +
                "An administrator can inspect Entra sign-in logs using the correlation ID. No policy bypass or automatic flow fallback is attempted.");
        }
        catch (OperationCanceledException)
        {
            await output.WriteLineAsync("Graph probe canceled or its authentication/request time limit expired. Run again when ready to sign in.");
        }
        catch (HttpRequestException)
        {
            await output.WriteLineAsync("Graph connection failed. Check network connectivity and retry the probe manually.");
        }
        catch (JsonException)
        {
            await output.WriteLineAsync("Graph returned an invalid or unexpected JSON response.");
        }
        catch (Exception)
        {
            await output.WriteLineAsync("Graph probe failed locally. Check browser launch, callback port availability, and local filesystem permissions. Sensitive exception details are suppressed.");
        }
        finally
        {
            Console.CancelKeyPress -= cancel;
        }
        return 1;
    }

    private static async Task<AuthenticationResult> AcquireTokenAsync(
        GraphMsalSession session, GraphProbeSettings settings, IHostEnvironment environment,
        IGraphClientFactory clientFactory, TextWriter output, CancellationToken cancellationToken)
    {
        var application = session.Application;
        var account = await session.SelectedAccountAsync(cancellationToken);
        if (account != null)
        {
            if (!string.IsNullOrWhiteSpace(settings.Username) && !string.Equals(account.Username, settings.Username, StringComparison.OrdinalIgnoreCase))
                await output.WriteLineAsync($"Warning: connected account {account.Username} does not match configured username {settings.Username}.");
            try
            {
                var result = await application.AcquireTokenSilent(settings.Scopes, account).ExecuteAsync(cancellationToken);
                session.VerifyCalendar(await VerifyCalendarAsync(result.AccessToken, cancellationToken));
                await session.SaveChangesAsync(cancellationToken);
                await output.WriteLineAsync("Authentication acquired silently (MSAL handles expiration and refresh).");
                return result;
            }
            catch (MsalUiRequiredException)
            {
                await output.WriteLineAsync("Cached authentication requires user interaction or renewed consent.");
            }
        }

        using var candidate = await GraphMsalSession.OpenAsync(settings, environment, clientFactory,
            new FileGraphTokenCacheStore(environment), false, cancellationToken);
        application = candidate.Application;
        var state = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var urlBuilder = application.GetAuthorizationRequestUrl(settings.Scopes)
            .WithPkce(out var verifier)
            .WithExtraQueryParameters(new Dictionary<string, string> { ["state"] = state });
        if (!string.IsNullOrWhiteSpace(settings.Username))
        {
            urlBuilder.WithLoginHint(settings.Username);
        }
        var authorizationUri = await urlBuilder.ExecuteAsync(cancellationToken);
        await output.WriteLineAsync("Opening Microsoft sign-in in your browser. Use only the IT-authorized account and complete required MFA/consent.");
        var code = await GraphAuthorizationCallback.ReceiveCodeAsync(settings.RedirectUri, state,
            () => Process.Start(new ProcessStartInfo(authorizationUri.AbsoluteUri) { UseShellExecute = true }), cancellationToken);
        var interactive = await application.AcquireTokenByAuthorizationCode(settings.Scopes, code)
            .WithPkceCodeVerifier(verifier).ExecuteAsync(cancellationToken);
        var calendar = await VerifyCalendarAsync(interactive.AccessToken, cancellationToken);
        await candidate.RememberAccountAsync(interactive.Account, calendar, cancellationToken);
        if (!string.IsNullOrWhiteSpace(settings.Username) && !string.Equals(interactive.Account.Username, settings.Username, StringComparison.OrdinalIgnoreCase))
            await output.WriteLineAsync($"Warning: connected account {interactive.Account.Username} does not match configured username {settings.Username}. Authentication was saved.");
        return interactive;
    }

    public static async Task<int> CheckCalendarAsync(
        HttpClient http, string accessToken, TextWriter output, CancellationToken cancellationToken = default)
    {
        using var calendar = await GetAsync(http,
            "me/calendar?$select=id,name,owner",
            accessToken, output, cancellationToken);
        if (calendar == null) return 1;
        if (!calendar.RootElement.TryGetProperty("id", out var id) || string.IsNullOrWhiteSpace(id.GetString()))
        {
            throw new JsonException();
        }
        var data = calendar.RootElement;
        var ownerEmail = data.TryGetProperty("owner", out var owner) && owner.ValueKind == JsonValueKind.Object &&
            owner.TryGetProperty("address", out var address) && address.ValueKind == JsonValueKind.String
                ? address.GetString() : null;
        if (!GraphCalendarIdentity.IsValidOwner(ownerEmail))
        {
            await output.WriteLineAsync("Microsoft did not return a valid calendar owner. No events were read or changed.");
            return 1;
        }
        await output.WriteLineAsync($"Calendar access succeeded for {ownerEmail} (read-only metadata). No events were read or changed.");
        return 0;
    }

    private static async Task<GraphCalendarIdentity> VerifyCalendarAsync(string token, CancellationToken cancellationToken)
    {
        using var handler = new HttpClientHandler { AllowAutoRedirect = false };
        using var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(60) };
        return await GraphCalendarAccess.VerifyAsync(http, token, cancellationToken);
    }

    private static async Task<JsonDocument?> GetAsync(
        HttpClient http, string path, string accessToken, TextWriter output, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://graph.microsoft.com/v1.0/{path}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var guidance = response.StatusCode switch
            {
                HttpStatusCode.Unauthorized => "Token rejected or additional claims required. Check Entra sign-in logs/Conditional Access and rerun authentication as directed by the administrator.",
                HttpStatusCode.Forbidden => "Verify delegated Calendars.ReadWrite consent for this app and the signed-in owner's Exchange calendar access.",
                HttpStatusCode.NotFound => "Verify Exchange Online mailbox provisioning and the signed-in account's default calendar.",
                HttpStatusCode.TooManyRequests => "Graph throttled this request. Retry manually after the server's Retry-After interval.",
                _ => "Verify mailbox provisioning and Graph service availability; retry manually when resolved.",
            };
            await output.WriteLineAsync($"Graph {(int)response.StatusCode} for /me/calendar. {guidance}");
            // Do not echo raw response bodies/headers, which can contain sensitive diagnostics.
            return null;
        }
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
    }
}
