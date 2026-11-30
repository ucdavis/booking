using System.Collections.Specialized;
using System.Net;
using System.Net.Sockets;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Server.Development.Graph;

namespace Server.Tests.Development;

public class GraphAuthorizationCallbackTests
{
    [Fact]
    public async Task Busy_callback_port_does_not_open_browser()
    {
        using var occupied = new TcpListener(IPAddress.Loopback, 0);
        occupied.Start();
        var port = ((IPEndPoint)occupied.LocalEndpoint).Port;
        var opened = false;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var action = () => GraphAuthorizationCallback.ReceiveCodeAsync(
            new Uri($"http://localhost:{port}/auth/callback"), "state", () => opened = true, timeout.Token);

        await action.Should().ThrowAsync<GraphProbeConfigurationException>();
        opened.Should().BeFalse();
    }

    [Fact]
    public async Task Cancellation_stops_waiting_for_a_callback()
    {
        using var selector = new TcpListener(IPAddress.Loopback, 0);
        selector.Start();
        var port = ((IPEndPoint)selector.LocalEndpoint).Port;
        selector.Stop();
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var action = () => GraphAuthorizationCallback.ReceiveCodeAsync(
            new Uri($"http://localhost:{port}/auth/callback"), "state", cancellation.Cancel, cancellation.Token);

        await action.Should().ThrowAsync<OperationCanceledException>();
    }

    [Theory]
    [InlineData(null, "code", null)]
    [InlineData("wrong-state", "code", null)]
    [InlineData("expected", null, null)]
    [InlineData("expected", "", null)]
    [InlineData("expected", "code", "access_denied")]
    public void Rejects_invalid_responses_without_exposing_response_values(string? state, string? code, string? error)
    {
        var query = new NameValueCollection { ["state"] = state, ["code"] = code };
        if (error != null) query["error"] = error;
        query["error_description"] = "sensitive-description";
        var action = () => GraphAuthorizationCallback.ValidateResponse(query, "expected");
        action.Should().Throw<GraphProbeConfigurationException>().WithMessage("*")
            .Which.Message.Should().NotContain("sensitive-description").And.NotContain("wrong-state");
    }

    [Theory]
    [InlineData("state")]
    [InlineData("code")]
    public void Rejects_duplicate_security_parameters(string duplicate)
    {
        var query = new NameValueCollection { ["state"] = "expected", ["code"] = "code" };
        query.Add(duplicate, query[duplicate]);
        var action = () => GraphAuthorizationCallback.ValidateResponse(query, "expected");
        action.Should().Throw<GraphProbeConfigurationException>();
    }

    [Theory]
    [InlineData("https://example.test/auth/callback")]
    [InlineData("http://0.0.0.0:5000/auth/callback")]
    [InlineData("http://localhost:5000/")]
    [InlineData("http://localhost:5000/auth/callback?x=1")]
    [InlineData("http://localhost:5000/auth/callback#fragment")]
    [InlineData("http://user@localhost:5000/auth/callback")]
    [InlineData("")]
    public void Rejects_nonlocal_or_ambiguous_redirects(string redirect)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Azure:ClientSecret"] = "fake-secret",
            ["Graph:RedirectUri"] = redirect,
        }).Build();
        var action = () => GraphProbeSettings.Read(configuration);
        action.Should().Throw<GraphProbeConfigurationException>().Which.Message.Should().Contain("Graph__RedirectUri");
    }

    [Theory]
    [InlineData("expected", true)]
    [InlineData("wrong", false)]
    public async Task Local_listener_receives_callback_and_validates_state(string state, bool success)
    {
        // Select a free loopback test port; no Microsoft endpoints or browser are involved.
        using var portSelector = new TcpListener(IPAddress.Loopback, 0);
        portSelector.Start();
        var port = ((IPEndPoint)portSelector.LocalEndpoint).Port;
        portSelector.Stop();
        var redirect = new Uri($"http://localhost:{port}/auth/callback");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        using var http = new HttpClient();
        Task<HttpResponseMessage>? responseTask = null;
        var receive = GraphAuthorizationCallback.ReceiveCodeAsync(redirect, "expected", () =>
        {
            responseTask = http.GetAsync($"{redirect}?state={state}&code=fake-code", timeout.Token);
        }, timeout.Token);
        if (success)
        {
            (await receive).Should().Be("fake-code");
        }
        else
        {
            var action = async () => await receive;
            await action.Should().ThrowAsync<GraphProbeConfigurationException>();
        }
        using var response = await responseTask!;
        response.StatusCode.Should().Be(success ? HttpStatusCode.OK : HttpStatusCode.BadRequest);
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
        (await response.Content.ReadAsStringAsync(timeout.Token)).Should().NotContain("fake-code");
    }
}
