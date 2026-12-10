using Microsoft.Identity.Client;

namespace Server.Development.Graph;

/// <summary>MSAL owns token contents; the configured store owns persistence.</summary>
public sealed class GraphMsalSession : IDisposable
{
    public IConfidentialClientApplication Application { get; }
    private readonly IGraphTokenCacheStore _store;
    private readonly GraphProbeSettings _settings;
    private readonly string _environment;
    private string? _accountId;
    public string? CalendarEmail { get; private set; }
    public string? CalendarId { get; private set; }
    private bool _changed;
    private bool _loaded;
    private byte[] _cacheBytes = [];

    private GraphMsalSession(IConfidentialClientApplication application, IGraphTokenCacheStore store,
        GraphProbeSettings settings, string environment)
    {
        Application = application;
        _store = store;
        _settings = settings;
        _environment = environment;
    }

    public static Task<GraphMsalSession> OpenAsync(GraphProbeSettings settings, IHostEnvironment environment,
        IGraphClientFactory clientFactory, CancellationToken cancellationToken = default) =>
        OpenAsync(settings, environment, clientFactory, new FileGraphTokenCacheStore(environment), true, cancellationToken);

    public static async Task<GraphMsalSession> OpenAsync(GraphProbeSettings settings, IHostEnvironment environment,
        IGraphClientFactory clientFactory, IGraphTokenCacheStore store, bool loadExisting, CancellationToken cancellationToken)
    {
        // Do not create a client or read any credentials before enforcing the local-file boundary.
        if (store is FileGraphTokenCacheStore && !environment.IsDevelopment())
            throw new InvalidOperationException("The plaintext Graph token cache is available only in Development.");
        var application = await clientFactory.CreateAsync(settings, cancellationToken);
        var session = new GraphMsalSession(application, store, settings, environment.EnvironmentName);
        if (loadExisting)
        {
            var saved = await store.ReadAsync(settings, cancellationToken);
            if (saved != null)
            {
                session._cacheBytes = Convert.FromBase64String(saved.Cache);
                session._accountId = saved.AccountId;
                session.CalendarEmail = saved.CalendarEmail;
                session.CalendarId = saved.CalendarId;
            }
        }
        application.UserTokenCache.SetBeforeAccess(args =>
        {
            if (session._loaded) return;
            try
            {
                if (session._cacheBytes.Length > 0)
                    args.TokenCache.DeserializeMsalV3(session._cacheBytes, shouldClearExistingCache: true);
                session._loaded = true;
            }
            catch (Exception)
            {
                throw new GraphProbeConfigurationException("The saved MSAL cache could not be loaded. Reconnect the calendar; sensitive cache details are suppressed.", reconnectAllowed: true);
            }
        });
        application.UserTokenCache.SetAfterAccess(args =>
        {
            if (!args.HasStateChanged) return;
            session._cacheBytes = args.TokenCache.SerializeMsalV3();
            session._changed = true;
        });
        return session;
    }

    public async Task RememberAccountAsync(IAccount account, GraphCalendarIdentity calendar, CancellationToken cancellationToken)
    {
        VerifyCalendar(calendar);
        _accountId = account.HomeAccountId.Identifier;
        _changed = true;
        await SaveChangesAsync(cancellationToken);
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        if (!_changed || _accountId == null) return;
        if (CalendarId == null || CalendarEmail == null)
            throw new GraphProbeConfigurationException("Verify calendar access before saving this connection.");
        var saved = new GraphTokenCacheSnapshot(2, _environment, _settings.TenantId, _settings.ClientId,
            CalendarEmail, _accountId, Convert.ToBase64String(_cacheBytes), DateTimeOffset.UtcNow, CalendarId);
        await _store.WriteAsync(_settings, saved, cancellationToken);
        _changed = false;
    }

    public void VerifyCalendar(GraphCalendarIdentity calendar)
    {
        if ((CalendarId != null && !string.Equals(CalendarId, calendar.Id, StringComparison.Ordinal)) ||
            (CalendarEmail != null && !string.Equals(CalendarEmail, calendar.OwnerEmail, StringComparison.OrdinalIgnoreCase)))
            throw new GraphProbeConfigurationException("The signed-in account's default calendar changed from the saved connection. Reconnect to authorize using the current calendar.");
        if (CalendarId == null || CalendarEmail == null) _changed = true;
        CalendarId = calendar.Id;
        CalendarEmail = calendar.OwnerEmail;
    }

    public async Task<IAccount?> SelectedAccountAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var accounts = await ((IClientApplicationBase)Application).GetAccountsAsync();
        if (_accountId == null) return null;
        var account = accounts.SingleOrDefault(account => account.HomeAccountId.Identifier == _accountId);
        if (account == null)
            throw new GraphProbeConfigurationException("The saved Graph account was not found in its token cache. Reconnect the calendar.", reconnectAllowed: true);
        return account;
    }

    public void Dispose()
    {
        Application.UserTokenCache.SetBeforeAccess((TokenCacheCallback?)null);
        Application.UserTokenCache.SetAfterAccess((TokenCacheCallback?)null);
    }
}
