using System.Collections.Specialized;
using System.Net;
using System.Text;
using System.Text.Json;
using Azure;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Identity.Client;
using Microsoft.Identity.Client.Extensions.Msal;
using Server.Development.Graph;
using Server.Services;

namespace Server.Tests.Development;

public class GraphTokenCacheTests
{
    [Fact]
    public async Task Verified_reconnect_is_saved_once_and_can_be_reloaded_after_restart()
    {
        var fixture = new Fixture();
        await fixture.ConnectAsync();
        fixture.Secrets.Writes.Should().Be(1);
        fixture.Secrets.LastWriteName.Should().Be(KeyVaultGraphTokenCacheStore.CacheSecretName);
        fixture.Access.Calls.Should().Be(1);
        fixture.Access.WritesObserved.Should().Be(0);
        fixture.Secrets.Value.Should().NotContain("local-secret");
        var afterRestart = fixture.Connection();
        var status = await afterRestart.StatusAsync(default);
        status.Connected.Should().BeTrue();
        status.TestMeetingEnabled.Should().BeTrue();
        fixture.Secrets.LastReadName.Should().Be(KeyVaultGraphTokenCacheStore.CacheSecretName);
        fixture.Secrets.Writes.Should().Be(1);
        await afterRestart.CheckAsync(default);
        fixture.Secrets.Writes.Should().Be(1, "reusing a valid token must not create a vault version");
    }

    [Theory]
    [InlineData("wrong-calendar")]
    [InlineData("token-exchange")]
    [InlineData("save")]
    public async Task Failed_reconnect_does_not_replace_the_saved_connection_or_report_success(string failure)
    {
        var fixture = new Fixture();
        await fixture.ConnectAsync();
        var previous = fixture.Secrets.Value;
        var connection = fixture.Connection();
        if (failure == "wrong-calendar") fixture.Access.Fail = true;
        if (failure == "token-exchange") fixture.Http.FailExchange = true;
        if (failure == "save") fixture.Secrets.FailWrite = true;
        var action = () => fixture.ConnectAsync(connection);
        await action.Should().ThrowAsync<Exception>();
        fixture.Secrets.Value.Should().Be(previous);
        (await fixture.Connection().StatusAsync(default)).Connected.Should().BeTrue();
    }

    [Fact]
    public async Task Refresh_saves_a_new_version_and_the_refreshed_cache_is_reusable()
    {
        var fixture = new Fixture();
        await fixture.ConnectAsync();
        // Simulate an expired access token in the serialized MSAL cache without sleeps or live credentials.
        var snapshot = JsonSerializer.Deserialize<GraphTokenCacheSnapshot>(fixture.Secrets.Value!)!;
        var cache = System.Text.Json.Nodes.JsonNode.Parse(Convert.FromBase64String(snapshot.Cache))!;
        foreach (var entry in cache["AccessToken"]!.AsObject())
        {
            entry.Value!["expires_on"] = "1";
            entry.Value["extended_expires_on"] = "1";
        }
        fixture.Secrets.Value = GraphTokenCacheDocument.Serialize(snapshot with { Cache = Convert.ToBase64String(Encoding.UTF8.GetBytes(cache.ToJsonString())) });
        await fixture.Connection().CheckAsync(default);
        fixture.Http.Refreshes.Should().Be(1);
        fixture.Secrets.Writes.Should().Be(2);
        await fixture.Connection().CheckAsync(default);
        fixture.Http.Refreshes.Should().Be(1);
        fixture.Secrets.Writes.Should().Be(2);
    }

    [Fact]
    public async Task A_save_failure_during_refresh_is_not_reported_as_a_successful_check()
    {
        var fixture = new Fixture();
        await fixture.ConnectAsync();
        var snapshot = JsonSerializer.Deserialize<GraphTokenCacheSnapshot>(fixture.Secrets.Value!)!;
        var cache = System.Text.Json.Nodes.JsonNode.Parse(Convert.FromBase64String(snapshot.Cache))!;
        foreach (var entry in cache["AccessToken"]!.AsObject()) entry.Value!["expires_on"] = "1";
        fixture.Secrets.Value = GraphTokenCacheDocument.Serialize(snapshot with { Cache = Convert.ToBase64String(Encoding.UTF8.GetBytes(cache.ToJsonString())) });
        fixture.Secrets.FailWrite = true;
        var action = () => fixture.Connection().CheckAsync(default);
        await action.Should().ThrowAsync<GraphProbeConfigurationException>().WithMessage("*save outcome may be uncertain*");
    }

    [Theory]
    [InlineData("wrong-environment")]
    [InlineData("wrong-client")]
    [InlineData("invalid-owner")]
    [InlineData("invalid-json")]
    [InlineData("invalid-cache")]
    public async Task Invalid_cache_is_not_loaded_and_can_be_replaced_by_a_verified_reconnect(string failure)
    {
        var fixture = new Fixture();
        await fixture.ConnectAsync();
        var snapshot = JsonSerializer.Deserialize<GraphTokenCacheSnapshot>(fixture.Secrets.Value!)!;
        fixture.Secrets.Value = failure switch
        {
            "wrong-environment" => GraphTokenCacheDocument.Serialize(snapshot with { Environment = "other" }),
            "wrong-client" => GraphTokenCacheDocument.Serialize(snapshot with { ClientId = Guid.NewGuid().ToString() }),
            "invalid-owner" => GraphTokenCacheDocument.Serialize(snapshot with { CalendarEmail = "not-an-email" }),
            "invalid-json" => "private-corrupt-data",
            _ => GraphTokenCacheDocument.Serialize(snapshot with { Cache = "not-base64" }),
        };
        var status = () => fixture.Connection().StatusAsync(default);
        var error = (await status.Should().ThrowAsync<GraphProbeConfigurationException>()).Which;
        error.ToString().Should().NotContain("private-corrupt-data");
        await fixture.ConnectAsync();
        (await fixture.Connection().StatusAsync(default)).Connected.Should().BeTrue();
    }

    [Fact]
    public async Task Oversized_encoded_payload_is_rejected_before_any_vault_write()
    {
        var fixture = new Fixture();
        var store = new KeyVaultGraphTokenCacheStore(fixture.Secrets, fixture.Environment);
        var settings = GraphProbeSettings.Read(fixture.Configuration, hosted: true);
        var snapshot = new GraphTokenCacheSnapshot(1, fixture.Environment.EnvironmentName, settings.TenantId, settings.ClientId,
            "calendar@example.edu", "account", Convert.ToBase64String(new byte[20_000]), DateTimeOffset.UtcNow);
        var action = () => store.WriteAsync(settings, snapshot, default);
        await action.Should().ThrowAsync<GraphProbeConfigurationException>().WithMessage("*25 KB*");
        fixture.Secrets.Writes.Should().Be(0);
    }

    [Theory]
    [InlineData(403, "Forbidden")]
    [InlineData(404, "VaultNotFound")]
    public async Task Vault_errors_are_not_mistaken_for_an_empty_connection(int status, string errorCode)
    {
        var fixture = new Fixture();
        fixture.Secrets.ReadError = new RequestFailedException(status, "private-azure-details", errorCode, null);
        var action = () => fixture.Connection().StatusAsync(default);
        var error = (await action.Should().ThrowAsync<GraphProbeConfigurationException>()).Which;
        error.ToString().Should().NotContain("private-azure-details");
    }

    [Fact]
    public async Task A_missing_cache_secret_is_a_disconnected_state_not_a_failure()
    {
        var fixture = new Fixture();
        (await fixture.Connection().StatusAsync(default)).Connected.Should().BeFalse();
        fixture.Secrets.Writes.Should().Be(0);
    }

    [Fact]
    public async Task Hosted_connections_use_graph_credentials_and_store_only_tokens_in_vault()
    {
        var fixture = new Fixture();
        var credentialSecrets = new GraphSecretStub { Value = "existing-deployed-secret" };
        var settings = GraphProbeSettings.Read(fixture.Configuration, hosted: true);
        var client = await new GraphClientFactory(credentialSecrets).CreateAsync(settings, default);
        client.AppConfig.ClientSecret.Should().Be("existing-deployed-secret");
        credentialSecrets.Reads.Should().ContainSingle().Which.Name.Should().Be(GraphClientFactory.ClientSecretName);
        fixture.Secrets.Reads.Should().Be(0, "the credential and token cache are separate secrets");

        await fixture.ConnectAsync();
        fixture.Secrets.Writes.Should().Be(1, "the verified token cache still belongs in Key Vault");
        fixture.Secrets.LastWriteName.Should().Be(KeyVaultGraphTokenCacheStore.CacheSecretName);
        fixture.Secrets.Value.Should().NotContain("existing-deployed-secret");
        (await fixture.Connection().StatusAsync(default)).Connected.Should().BeTrue();
        fixture.Secrets.Reads.Should().Be(1, "only the token cache is read from Key Vault");
    }

    [Theory]
    [InlineData("prod")]
    [InlineData("Production")]
    [InlineData("Staging")]
    public async Task Other_environments_disallow_test_meetings(string environment)
    {
        var fixture = new Fixture();
        fixture.Environment.EnvironmentName = environment;
        var meeting = () => fixture.Connection().CreateTestMeetingAsync("recipient@example.edu", default);
        await meeting.Should().ThrowAsync<GraphProbeConfigurationException>().WithMessage("*only in Development and test*");
        fixture.Secrets.Reads.Should().Be(0);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("test")]
    public async Task Allowed_environments_advertise_meetings_and_reach_the_account_check(string environment)
    {
        var fixture = new Fixture();
        fixture.Environment.EnvironmentName = environment;
        if (environment == "Development")
            fixture.Configuration["Graph:RedirectUri"] = "http://localhost:5173/api/development-graph/callback";
        var connection = fixture.Connection();
        (await connection.StatusAsync(default)).TestMeetingEnabled.Should().BeTrue();
        var meeting = () => connection.CreateTestMeetingAsync("recipient@example.edu", default);
        await meeting.Should().ThrowAsync<GraphTestMeetingException>().WithMessage("*No cached Microsoft account*");
    }

    [Fact]
    public async Task Local_store_reopens_saved_connection_without_accessing_key_vault()
    {
        var fixture = new Fixture();
        var root = Path.Combine(Path.GetTempPath(), $"booking-graph-store-{Guid.NewGuid()}");
        var environment = new TestEnvironment("Development") { ContentRootPath = root };
        fixture.Configuration["Graph:RedirectUri"] = "http://localhost:5173/api/development-graph/callback";
        var store = new FileGraphTokenCacheStore(environment);
        try
        {
            var connection = new DevelopmentGraphConnection(fixture.Configuration, environment, fixture.Factory, store, fixture.Access);
            await fixture.ConnectAsync(connection);
            var reopened = new DevelopmentGraphConnection(fixture.Configuration, environment, fixture.Factory, new FileGraphTokenCacheStore(environment), fixture.Access);
            (await reopened.StatusAsync(default)).Connected.Should().BeTrue();
            fixture.Secrets.Writes.Should().Be(0);
            fixture.Secrets.Reads.Should().Be(0);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public async Task Existing_local_msal_cache_is_preserved_when_reading_the_new_store()
    {
        var fixture = new Fixture();
        var root = Path.Combine(Path.GetTempPath(), $"booking-graph-legacy-{Guid.NewGuid()}");
        var environment = new TestEnvironment("Development") { ContentRootPath = root };
        fixture.Configuration["Graph:RedirectUri"] = "http://localhost:5173/api/development-graph/callback";
        var settings = GraphProbeSettings.Read(fixture.Configuration);
        var directory = Path.Combine(root, ".graph-token-cache");
        Directory.CreateDirectory(directory);
        var cacheId = $"{settings.TenantId}.{settings.ClientId}";
        var application = await fixture.Factory.CreateAsync(settings, default);
        var storage = new StorageCreationPropertiesBuilder($"{cacheId}.msalcache", directory).WithUnprotectedFile().Build();
        var helper = await MsalCacheHelper.CreateAsync(storage);
        helper.RegisterCache(application.UserTokenCache);
        try
        {
            var token = await application.AcquireTokenByAuthorizationCode(settings.Scopes, "fake-code").ExecuteAsync();
            await File.WriteAllTextAsync(Path.Combine(directory, $"{cacheId}.account"), token.Account.HomeAccountId.Identifier);
            helper.UnregisterCache(application.UserTokenCache);
            var connection = new DevelopmentGraphConnection(fixture.Configuration, environment, fixture.Factory,
                new FileGraphTokenCacheStore(environment), fixture.Access);
            (await connection.StatusAsync(default)).Connected.Should().BeTrue();
            await connection.CheckAsync(default);
            fixture.Http.Refreshes.Should().Be(0);
            fixture.Secrets.Reads.Should().Be(0);
        }
        finally
        {
            helper.UnregisterCache(application.UserTokenCache);
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    [Fact]
    public async Task Canceled_code_exchange_does_not_save_a_new_version()
    {
        var fixture = new Fixture();
        await fixture.ConnectAsync();
        var previous = fixture.Secrets.Value;
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var action = () => fixture.Connection().CompleteAsync(new NameValueCollection { ["state"] = "state", ["code"] = "fake-code" },
            "state", "verifier", cancellation.Token);
        await action.Should().ThrowAsync<OperationCanceledException>();
        fixture.Secrets.Writes.Should().Be(1);
        fixture.Secrets.Value.Should().Be(previous);
    }

    [Theory]
    [InlineData("http://booking.example.edu/api/development-graph/callback")]
    [InlineData("https://localhost/api/development-graph/callback")]
    [InlineData("https://booking.example.edu/api/development-graph/callback?query=value")]
    public void Hosted_callbacks_require_public_https_without_query_parameters(string redirect)
    {
        var fixture = new Fixture();
        fixture.Configuration["Graph:RedirectUri"] = redirect;
        var action = () => GraphProbeSettings.Read(fixture.Configuration, hosted: true);
        action.Should().Throw<GraphProbeConfigurationException>();
    }

    [Fact]
    public async Task Connection_uses_the_calendar_returned_by_Microsoft_without_an_email_setting()
    {
        var fixture = new Fixture();
        fixture.Access.OwnerEmail = "another-calendar@example.edu";
        fixture.Access.CalendarId = "another-calendar-id";
        await fixture.ConnectAsync();
        var status = await fixture.Connection().StatusAsync(default);
        status.CalendarEmail.Should().Be("another-calendar@example.edu");
        var saved = JsonSerializer.Deserialize<GraphTokenCacheSnapshot>(fixture.Secrets.Value!)!;
        saved.CalendarId.Should().Be("another-calendar-id");
        saved.CalendarEmail.Should().Be("another-calendar@example.edu");
        saved.Version.Should().Be(2);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Changed_default_calendar_requires_reconnect_before_the_saved_identity_is_replaced(bool changeOwner)
    {
        var fixture = new Fixture();
        await fixture.ConnectAsync();
        var previous = fixture.Secrets.Value;
        if (changeOwner) fixture.Access.OwnerEmail = "another-calendar@example.edu";
        else fixture.Access.CalendarId = "another-calendar-id";
        var check = () => fixture.Connection().CheckAsync(default);
        await check.Should().ThrowAsync<GraphProbeConfigurationException>().WithMessage("*Reconnect*");
        fixture.Secrets.Value.Should().Be(previous);
        fixture.Secrets.Writes.Should().Be(1);
        await fixture.ConnectAsync();
        (await fixture.Connection().CheckAsync(default)).Succeeded.Should().BeTrue();
        fixture.Secrets.Writes.Should().Be(2);
    }

    [Fact]
    public async Task Old_snapshot_without_a_calendar_id_is_upgraded_after_verification()
    {
        var fixture = new Fixture();
        await fixture.ConnectAsync();
        var previous = JsonSerializer.Deserialize<GraphTokenCacheSnapshot>(fixture.Secrets.Value!)!;
        fixture.Secrets.Value = GraphTokenCacheDocument.Serialize(previous with { Version = 1, CalendarId = null });
        (await fixture.Connection().StatusAsync(default)).Connected.Should().BeTrue();
        (await fixture.Connection().CheckAsync(default)).Succeeded.Should().BeTrue();
        var upgraded = JsonSerializer.Deserialize<GraphTokenCacheSnapshot>(fixture.Secrets.Value!)!;
        upgraded.Version.Should().Be(2);
        upgraded.CalendarId.Should().Be(fixture.Access.CalendarId);
    }

    private sealed class Fixture
    {
        public MemorySecrets Secrets { get; } = new();
        public TokenHttp Http { get; } = new();
        public Verification Access { get; }
        public IConfigurationRoot Configuration { get; } = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Auth:TenantId"] = "11111111-1111-1111-1111-111111111111",
            ["Auth:ClientId"] = "22222222-2222-2222-2222-222222222222",
            ["Graph:RedirectUri"] = "https://booking.example.edu/api/development-graph/callback",
        }).Build();
        public TestEnvironment Environment { get; } = new("test");
        public FakeClientFactory Factory { get; }
        public Fixture() { Factory = new(Http); Access = new(Secrets); }
        public DevelopmentGraphConnection Connection() => new(Configuration, Environment, Factory,
            new KeyVaultGraphTokenCacheStore(Secrets, Environment), Access);
        public Task ConnectAsync(DevelopmentGraphConnection? connection = null) => (connection ?? Connection()).CompleteAsync(
            new NameValueCollection { ["state"] = "expected-state", ["code"] = "fake-code" }, "expected-state", "pkce-verifier", default);
    }

    private sealed class MemorySecrets : ISecretsService
    {
        public string? Value { get; set; }
        public bool FailWrite { get; set; }
        public Exception? ReadError { get; set; }
        public string? LastReadName { get; private set; }
        public string? LastWriteName { get; private set; }
        public int Reads { get; private set; }
        public int Writes { get; private set; }
        public Task<string> GetSecretAsync(string secretName, CancellationToken cancellationToken = default)
        {
            Reads++;
            LastReadName = secretName;
            cancellationToken.ThrowIfCancellationRequested();
            if (ReadError != null) return Task.FromException<string>(ReadError);
            return Value == null ? Task.FromException<string>(new RequestFailedException(404, "not found", "SecretNotFound", null)) : Task.FromResult(Value);
        }
        public Task SetSecretAsync(string secretName, string value, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (FailWrite) throw new InvalidOperationException("private-save-details");
            LastWriteName = secretName;
            Writes++; Value = value; return Task.CompletedTask;
        }
    }

    private sealed class Verification(MemorySecrets secrets) : IGraphCalendarAccess
    {
        public bool Fail { get; set; }
        public int Calls { get; private set; }
        public int WritesObserved { get; private set; }
        public string OwnerEmail { get; set; } = "calendar@example.edu";
        public string CalendarId { get; set; } = "calendar-id";
        public Task<GraphCalendarIdentity> VerifyAsync(string accessToken, CancellationToken cancellationToken)
        {
            accessToken.Should().Be("fake-access-token");
            Calls++; WritesObserved = secrets.Writes;
            if (Fail) throw new GraphProbeConfigurationException("Calendar owner mismatch");
            return Task.FromResult(new GraphCalendarIdentity(CalendarId, OwnerEmail));
        }
    }

    private sealed class FakeClientFactory(TokenHttp http) : IGraphClientFactory
    {
        public Task<IConfidentialClientApplication> CreateAsync(GraphProbeSettings settings, CancellationToken cancellationToken) =>
            Task.FromResult(ConfidentialClientApplicationBuilder.Create(settings.ClientId).WithClientSecret("synthetic-client-secret")
                .WithAuthority($"https://login.microsoftonline.com/{settings.TenantId}").WithInstanceDiscovery(false)
                .WithRedirectUri(settings.RedirectUri.AbsoluteUri).WithHttpClientFactory(http).Build());
    }

    private sealed class TokenHttp : HttpMessageHandler, IMsalHttpClientFactory
    {
        public bool FailExchange { get; set; }
        public int Refreshes { get; private set; }
        public HttpClient GetHttpClient() => new(this, disposeHandler: false);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            const string root = "https://login.microsoftonline.com/11111111-1111-1111-1111-111111111111";
            if (request.Method == HttpMethod.Get)
                return Json(HttpStatusCode.OK, new { authorization_endpoint = root + "/oauth2/v2.0/authorize", token_endpoint = root + "/oauth2/v2.0/token", issuer = root + "/v2.0", jwks_uri = root + "/discovery/v2.0/keys" });
            var body = await request.Content!.ReadAsStringAsync(cancellationToken);
            if (body.Contains("grant_type=refresh_token")) Refreshes++;
            if (FailExchange) return Json(HttpStatusCode.BadRequest, new { error = "invalid_grant", error_description = "synthetic failure" });
            var claims = new { aud = "22222222-2222-2222-2222-222222222222", iss = root + "/v2.0", tid = "11111111-1111-1111-1111-111111111111", oid = "33333333-3333-3333-3333-333333333333", sub = "test-account", preferred_username = "calendar@example.edu", exp = DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds() };
            var idToken = Base64(new { alg = "none" }) + "." + Base64(claims) + ".";
            return Json(HttpStatusCode.OK, new { token_type = "Bearer", access_token = "fake-access-token", refresh_token = "synthetic-refresh-token", expires_in = 3600, scope = "https://graph.microsoft.com/Calendars.ReadWrite", id_token = idToken,
                client_info = Base64(new { uid = "33333333-3333-3333-3333-333333333333", utid = "11111111-1111-1111-1111-111111111111" }) });
        }
        private static string Base64(object value) => Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(value)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        private static HttpResponseMessage Json(HttpStatusCode status, object value) => new(status) { Content = new StringContent(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json") };
    }

    private sealed class TestEnvironment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "tests";
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
