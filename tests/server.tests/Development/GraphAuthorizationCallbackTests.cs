using System.Collections.Specialized;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Server.Development.Graph;

namespace Server.Tests.Development;

public class GraphAuthorizationCallbackTests
{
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
    [InlineData("https://example.test/api/development-graph/callback")]
    [InlineData("http://0.0.0.0:5173/api/development-graph/callback")]
    [InlineData("http://localhost:5173/")]
    [InlineData("http://localhost:5173/api/development-graph/callback?x=1")]
    [InlineData("http://localhost:5173/api/development-graph/callback#fragment")]
    [InlineData("http://user@localhost:5173/api/development-graph/callback")]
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

}
