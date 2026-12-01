using System.Collections.Specialized;
using Microsoft.Identity.Client;
using Microsoft.Identity.Client.Extensions.Msal;
using System.Text.RegularExpressions;
using System.Text.Json;

namespace Server.Development.Graph;

public sealed record GraphConnectionStatus(bool Configured, bool Connected, string? CalendarEmail, string? Username, string Message, string? LastError = null, bool TestMeetingEnabled = false);
public sealed record GraphConnectionCheck(bool Succeeded, string Message, string? Username = null);
public sealed record GraphAuthorizationStart(Uri Url, string Verifier)
{
    public override string ToString() => "Graph authorization attempt (details redacted)";
}

public interface IDevelopmentGraphConnection
{
    Task<GraphConnectionStatus> StatusAsync(CancellationToken cancellationToken);
    Task<GraphAuthorizationStart> BeginAsync(string state, CancellationToken cancellationToken);
    Task CompleteAsync(NameValueCollection query, string state, string verifier, CancellationToken cancellationToken);
    Task<GraphConnectionCheck> CheckAsync(CancellationToken cancellationToken);
    Task<GraphTestMeetingResult> CreateTestMeetingAsync(string recipientEmail, CancellationToken cancellationToken);
}

public sealed class DevelopmentGraphConnection(IConfiguration configuration, IHostEnvironment environment,
    IGraphClientFactory clientFactory, IGraphTokenCacheStore? tokenStore = null,
    IGraphCalendarAccess? calendarAccess = null) : IDevelopmentGraphConnection
{
    public const string CallbackPath = "/api/development-graph/callback";
    private readonly SemaphoreSlim _cacheLock = new(1, 1);
    private readonly IGraphTokenCacheStore _store = tokenStore ?? new FileGraphTokenCacheStore(environment);

    private GraphProbeSettings Settings()
    {
        var settings = GraphProbeSettings.Read(configuration, hosted: !environment.IsDevelopment());
        if (settings.RedirectUri.AbsolutePath != CallbackPath)
            throw new GraphProbeConfigurationException($"For the UI, configure Graph__RedirectUri with path {CallbackPath} on the approved application origin and register it as a Web redirect in Entra.");
        return settings;
    }

    public async Task<GraphConnectionStatus> StatusAsync(CancellationToken cancellationToken)
    {
        var settings = Settings();
        await _cacheLock.WaitAsync(cancellationToken);
        try
        {
            using var session = await GraphMsalSession.OpenAsync(settings, environment, clientFactory, _store, true, cancellationToken);
            var account = await session.SelectedAccountAsync(cancellationToken);
            return new(true, account != null, session.CalendarEmail, account?.Username,
                account == null ? "Not connected."
                    : "Authentication is cached. Run the read-only check to verify current calendar access.",
                TestMeetingEnabled: GraphTestMeeting.IsEnabled(environment));
        }
        finally { _cacheLock.Release(); }
    }

    public async Task<GraphAuthorizationStart> BeginAsync(string state, CancellationToken cancellationToken)
    {
        var settings = Settings();
        await _cacheLock.WaitAsync(cancellationToken);
        try
        {
            using var session = await GraphMsalSession.OpenAsync(settings, environment, clientFactory, _store, false, cancellationToken);
            var request = session.Application.GetAuthorizationRequestUrl(settings.Scopes)
                .WithPrompt(Prompt.ForceLogin)
                .WithPkce(out var verifier)
                .WithExtraQueryParameters(new Dictionary<string, string> { ["state"] = state });
            return new(await request.ExecuteAsync(cancellationToken), verifier);
        }
        finally { _cacheLock.Release(); }
    }

    public async Task CompleteAsync(NameValueCollection query, string state, string verifier, CancellationToken cancellationToken)
    {
        var code = GraphAuthorizationCallback.ValidateResponse(query, state);
        var settings = Settings();
        await _cacheLock.WaitAsync(cancellationToken);
        try
        {
            using var session = await GraphMsalSession.OpenAsync(settings, environment, clientFactory, _store, false, cancellationToken);
            var result = await session.Application.AcquireTokenByAuthorizationCode(settings.Scopes, code)
                .WithPkceCodeVerifier(verifier).ExecuteAsync(cancellationToken);
            if (calendarAccess == null)
                throw new GraphProbeConfigurationException("Calendar verification is not configured. The active connection was not replaced.");
            var calendar = await calendarAccess.VerifyAsync(result.AccessToken, cancellationToken);
            await session.RememberAccountAsync(result.Account, calendar, cancellationToken);
        }
        finally { _cacheLock.Release(); }
    }

    public async Task<GraphConnectionCheck> CheckAsync(CancellationToken cancellationToken)
    {
        var settings = Settings();
        await _cacheLock.WaitAsync(cancellationToken);
        try
        {
            using var session = await GraphMsalSession.OpenAsync(settings, environment, clientFactory, _store, true, cancellationToken);
            var account = await session.SelectedAccountAsync(cancellationToken);
            if (account == null) return new(false, "Connect the development calendar first.");
            var token = await session.Application.AcquireTokenSilent(settings.Scopes, account).ExecuteAsync(cancellationToken);
            if (calendarAccess == null)
                throw new GraphProbeConfigurationException("Calendar verification is not configured.");
            var calendar = await calendarAccess.VerifyAsync(token.AccessToken, cancellationToken);
            session.VerifyCalendar(calendar);
            await session.SaveChangesAsync(cancellationToken);
            return new(true, $"Calendar access succeeded for {calendar.OwnerEmail}. Identity and write access verified using read-only metadata; no events were read or changed.", token.Account.Username);
        }
        finally { _cacheLock.Release(); }
    }

    public async Task<GraphTestMeetingResult> CreateTestMeetingAsync(string recipientEmail, CancellationToken cancellationToken)
    {
        if (!GraphTestMeeting.IsEnabled(environment))
            throw new GraphProbeConfigurationException("Test meetings are available only in Development and test.");
        var settings = Settings();
        GraphTestMeeting.ValidateRecipient(recipientEmail);
        await _cacheLock.WaitAsync(cancellationToken);
        try
        {
            using var session = await GraphMsalSession.OpenAsync(settings, environment, clientFactory, _store, true, cancellationToken);
            var account = await session.SelectedAccountAsync(cancellationToken);
            if (account == null)
                throw new GraphTestMeetingException("No cached Microsoft account. Reconnect the development calendar.");
            // Booking identity is intentionally never used to select the Microsoft account.
            AuthenticationResult token;
            try { token = await session.Application.AcquireTokenSilent(settings.Scopes, account).ExecuteAsync(cancellationToken); }
            catch (MsalException ex)
            {
                throw new GraphTestMeetingException($"Silent Microsoft authentication failed. Reconnect the development calendar. {SafeError(ex)}");
            }
            if (calendarAccess == null)
                throw new GraphProbeConfigurationException("Calendar verification is not configured.");
            var calendar = await calendarAccess.VerifyAsync(token.AccessToken, cancellationToken);
            session.VerifyCalendar(calendar);
            await session.SaveChangesAsync(cancellationToken);
            using var handler = new HttpClientHandler { AllowAutoRedirect = false };
            using var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(60) };
            return await GraphTestMeeting.CreateAsync(http, token.AccessToken, calendar,
                recipientEmail, DateTimeOffset.UtcNow, cancellationToken);
        }
        finally { _cacheLock.Release(); }
    }

    public static string SafeError(Exception error) => error switch
    {
        GraphTestMeetingException meetingError => meetingError.Message,
        GraphProbeConfigurationException configurationError => configurationError.Message,
        MsalCachePersistenceException => "Local token cache unavailable. Check filesystem permissions for server/.graph-token-cache.",
        MsalException msalError => DescribeMsalError(msalError),
        _ => "The development calendar request failed. Check local configuration, token cache access, and network connectivity, then retry.",
    };

    private static string DescribeMsalError(MsalException error)
    {
        var code = error.ErrorCode ?? "";
        var safeCode = Regex.IsMatch(code, @"\A[a-zA-Z0-9_]{1,80}\z") ? code : "unknown";
        var service = error as MsalServiceException;
        var aadCodes = GetMicrosoftCodes(service?.ResponseBody);
        var guidance = aadCodes.Contains(50011)
            ? "Microsoft rejected the redirect URI. Compare the exact URI, including port and path, with the Web redirect URI on this application registration."
            : aadCodes.Contains(7000215) || aadCodes.Contains(7000222)
                ? "Microsoft rejected the application credential. Check the client secret value and expiration for this application registration."
                : error is MsalUiRequiredException
                    ? "Microsoft requires a new sign-in or consent. Connect the calendar again."
                    : error is MsalServiceException
                        ? "Microsoft's authentication service returned an error. Use the codes below to investigate the application registration or sign-in logs."
                        : "The Microsoft authentication library could not complete this step. Use the code below to investigate local configuration or connectivity.";
        var codes = aadCodes.Length == 0 ? "" : $"; Microsoft code(s): {string.Join(", ", aadCodes.Select(value => $"AADSTS{value}"))}";
        var status = service?.StatusCode > 0 ? $"; HTTP {service.StatusCode}" : "";
        var correlation = Guid.TryParse(error.CorrelationId, out var id) && id != Guid.Empty ? $"; correlation ID: {id}" : "";
        return $"{guidance} (MSAL code: {safeCode}{codes}{status}{correlation})";
    }

    private static int[] GetMicrosoftCodes(string? body)
    {
        if (string.IsNullOrEmpty(body) || body.Length > 65536) return [];
        try
        {
            using var json = JsonDocument.Parse(body);
            if (json.RootElement.ValueKind != JsonValueKind.Object ||
                !json.RootElement.TryGetProperty("error_codes", out var codes) || codes.ValueKind != JsonValueKind.Array)
                return [];
            return codes.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.Number && item.TryGetInt32(out _))
                .Select(item => item.GetInt32()).Where(value => value > 0 && value <= 999999999).Take(5).ToArray();
        }
        catch (JsonException) { return []; }
    }
}
