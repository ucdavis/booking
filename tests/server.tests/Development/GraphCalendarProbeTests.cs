using System.Net;
using System.Text;
using FluentAssertions;
using Microsoft.Identity.Client;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Server.Development.Graph;

namespace Server.Tests.Development;

public class GraphCalendarProbeTests
{
    [Fact]
    public async Task Connect_requests_fresh_signin_without_a_username_hint_and_preserves_state_and_pkce()
    {
        var root = Path.Combine(Path.GetTempPath(), $"booking-graph-test-{Guid.NewGuid()}");
        var environment = new TestEnvironment("Development") { ContentRootPath = root };
        var configuration = Configuration();
        configuration["Graph:RedirectUri"] = "http://localhost:5173/api/development-graph/callback";
        configuration["Graph:Username"] = "expected@example.test";
        try
        {
            var connection = new DevelopmentGraphConnection(configuration, environment, ClientFactory());
            using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var start = await connection.BeginAsync("test-state", cancellation.Token);
            var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(start.Url.Query);
            query["prompt"].Should().ContainSingle().Which.Should().Be("login");
            query.Should().NotContainKey("login_hint");
            query["state"].Should().ContainSingle().Which.Should().Be("test-state");
            query["code_challenge"].ToString().Should().NotBeNullOrEmpty();
            query["code_challenge_method"].ToString().Should().Be("S256");
            query["scope"].ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).Should().BeEquivalentTo(
                "https://graph.microsoft.com/Calendars.ReadWrite",
                "openid", "profile", "offline_access");
            start.Verifier.Should().NotBeNullOrEmpty();
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public async Task Test_meeting_without_a_cached_account_requires_explicit_reconnect()
    {
        var root = Path.Combine(Path.GetTempPath(), $"booking-graph-test-{Guid.NewGuid()}");
        var environment = new TestEnvironment("Development") { ContentRootPath = root };
        var configuration = Configuration();
        configuration["Graph:RedirectUri"] = "http://localhost:5173/api/development-graph/callback";
        configuration["Graph:Username"] = null;
        try
        {
            var connection = new DevelopmentGraphConnection(configuration, environment, ClientFactory());
            var action = () => connection.CreateTestMeetingAsync("recipient@example.edu", default);
            (await action.Should().ThrowAsync<GraphTestMeetingException>()).Which.Message
                .Should().Contain("No cached Microsoft account").And.Contain("Reconnect");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public async Task Development_cache_initializes_without_a_keyring_and_reopens()
    {
        var root = Path.Combine(Path.GetTempPath(), $"booking-graph-test-{Guid.NewGuid()}");
        var environment = new TestEnvironment("Development") { ContentRootPath = root };
        try
        {
            var settings = GraphProbeSettings.Read(Configuration());
            using (var session = await GraphMsalSession.OpenAsync(settings, environment, ClientFactory()))
                (await ((IClientApplicationBase)session.Application).GetAccountsAsync()).Should().BeEmpty();
            using (var session = await GraphMsalSession.OpenAsync(settings, environment, ClientFactory()))
                (await ((IClientApplicationBase)session.Application).GetAccountsAsync()).Should().BeEmpty();
            Directory.Exists(Path.Combine(root, ".graph-token-cache")).Should().BeTrue();
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public async Task Plaintext_cache_is_unavailable_outside_development()
    {
        var action = () => GraphMsalSession.OpenAsync(GraphProbeSettings.Read(Configuration()), new TestEnvironment("Production"), ClientFactory());
        await action.Should().ThrowAsync<InvalidOperationException>();
    }

    [Theory]
    [InlineData("Graph:RedirectUri")]
    [InlineData("Azure:ClientSecret")]
    public async Task Missing_required_configuration_stops_before_authentication(string missing)
    {
        var configuration = Configuration();
        configuration[missing] = null;
        using var output = new StringWriter();
        var result = await GraphCalendarProbe.RunAsync(configuration, new TestEnvironment("Development"), output, ClientFactory());
        result.Should().Be(1);
        output.ToString().Should().Contain($"Configure {missing.Replace(":", "__")}").And.NotContain("secret-value");
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public async Task Probe_is_unavailable_outside_development(string environment)
    {
        using var output = new StringWriter();
        var result = await GraphCalendarProbe.RunAsync(Configuration(), new TestEnvironment(environment), output, ClientFactory());

        result.Should().Be(1);
        output.ToString().Should().Contain("only in Development");
    }

    [Fact]
    public void Existing_azure_configuration_is_supported_for_confidential_authentication()
    {
        var settings = GraphProbeSettings.Read(Configuration());

        settings.ClientSecret.Should().Be("secret-value");
        settings.ToString().Should().NotContain("secret-value");
        settings.Scopes.Should().BeEquivalentTo(
            "https://graph.microsoft.com/Calendars.ReadWrite");
    }

    [Fact]
    public void Msal_handles_reserved_scopes()
    {
        var configuration = Configuration();
        configuration["Graph:Scopes"] = "https://graph.microsoft.com/Calendars.ReadWrite, offline_access openid profile";

        var settings = GraphProbeSettings.Read(configuration);

        settings.Scopes.Should().ContainSingle();
        settings.Scopes.Should().NotContain(scope => scope.Contains("offline_access"));
    }

    [Theory]
    [InlineData(".default")]
    [InlineData("User.Read")]
    [InlineData("Calendars.ReadWrite User.Read")]
    [InlineData("Calendars.Read.Shared")]
    [InlineData("Calendars.Read")]
    [InlineData("Calendars.ReadWrite.Shared")]
    [InlineData("User.ReadWrite")]
    [InlineData("Calendars.Read.Shared Mail.Read")]
    [InlineData("https://other.example/Calendars.Read")]
    public void Probe_rejects_unrelated_or_shared_write_scopes(string scopes)
    {
        var configuration = Configuration();
        configuration["Graph:Scopes"] = scopes;

        var action = () => GraphProbeSettings.Read(configuration);

        action.Should().Throw<GraphProbeConfigurationException>();
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData(null)]
    public async Task Missing_or_invalid_calendar_owner_does_not_report_success(string? ownerEmail)
    {
        using var handler = new GraphHandler(HttpStatusCode.OK, ownerEmail);
        using var http = new HttpClient(handler);
        using var output = new StringWriter();
        (await GraphCalendarProbe.CheckCalendarAsync(http, "fake-access-token", output)).Should().Be(1);
        handler.Paths.Should().Equal("/v1.0/me/calendar");
        output.ToString().Should().Contain("valid calendar owner").And.NotContain("Calendar access succeeded");
    }

    [Theory]
    [InlineData("different@example.edu")]
    [InlineData("CALENDAR@EXAMPLE.EDU")]
    public async Task Reports_the_signed_in_accounts_actual_calendar_owner(string ownerEmail)
    {
        using var handler = new GraphHandler(HttpStatusCode.OK, ownerEmail);
        using var http = new HttpClient(handler);
        using var output = new StringWriter();
        (await GraphCalendarProbe.CheckCalendarAsync(http, "fake-access-token", output)).Should().Be(0);
        output.ToString().Should().Contain(ownerEmail);
    }

    [Theory]
    [InlineData("Azure:TenantId", "not-a-tenant")]
    [InlineData("Azure:ClientId", "")]
    public void Invalid_required_settings_fail_locally(string key, string value)
    {
        var configuration = Configuration();
        configuration[key] = value;

        var action = () => GraphProbeSettings.Read(configuration);

        action.Should().Throw<GraphProbeConfigurationException>();
    }

    [Fact]
    public async Task Reads_only_the_signed_in_accounts_default_calendar_using_get()
    {
        using var handler = new GraphHandler(HttpStatusCode.OK);
        using var http = new HttpClient(handler);
        using var output = new StringWriter();

        var result = await GraphCalendarProbe.CheckCalendarAsync(http, "fake-access-token", output);

        result.Should().Be(0);
        handler.Paths.Should().Equal("/v1.0/me/calendar");
        output.ToString().Should().Contain("caes-dev-calendar@ucdavis.edu").And.Contain("Calendar access succeeded");
        output.ToString().Should().NotContain("fake-access-token");
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "Token rejected")]
    [InlineData(HttpStatusCode.Forbidden, "Exchange calendar access")]
    [InlineData(HttpStatusCode.NotFound, "mailbox provisioning")]
    [InlineData(HttpStatusCode.TooManyRequests, "throttled")]
    [InlineData(HttpStatusCode.InternalServerError, "service availability")]
    public async Task Calendar_failure_is_reported_without_echoing_sensitive_response_content(HttpStatusCode status, string guidance)
    {
        using var handler = new GraphHandler(status);
        using var http = new HttpClient(handler);
        using var output = new StringWriter();

        var result = await GraphCalendarProbe.CheckCalendarAsync(http, "fake-access-token", output);

        result.Should().Be(1);
        output.ToString().Should().Contain(guidance).And.NotContain("secret-response").And.NotContain("fake-access-token");
    }

    private static IGraphClientFactory ClientFactory() => new GraphClientFactory();

    private static IConfigurationRoot Configuration() => new ConfigurationBuilder().AddInMemoryCollection(
        new Dictionary<string, string?>
        {
            ["Graph:RedirectUri"] = "http://localhost:5000/auth/callback",
            ["Azure:TenantId"] = "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee",
            ["Azure:ClientId"] = "aaaaaaaa-1111-2222-3333-444444444444",
            ["Azure:ClientSecret"] = "secret-value",
        }).Build();

    private sealed class GraphHandler(HttpStatusCode calendarStatus,
        string? ownerEmail = "caes-dev-calendar@ucdavis.edu") : HttpMessageHandler
    {
        public List<string> Paths { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            request.Method.Should().Be(HttpMethod.Get);
            request.RequestUri!.Host.Should().Be("graph.microsoft.com");
            request.Headers.Authorization!.Scheme.Should().Be("Bearer");
            request.Headers.Authorization.Parameter.Should().Be("fake-access-token");
            Paths.Add(request.RequestUri.AbsolutePath);
            request.RequestUri.AbsolutePath.Should().Be("/v1.0/me/calendar");
            var status = calendarStatus;
            var body = status != HttpStatusCode.OK ? "secret-response" :
                System.Text.Json.JsonSerializer.Serialize(new { id = "calendar-id", name = "Calendar", owner = new { address = ownerEmail } });
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    private sealed class TestEnvironment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
