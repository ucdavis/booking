using System.Net;
using System.Text.Json;
using FluentAssertions;
using Server.Development.Graph;

namespace Server.Tests.Development;

public class GraphCalendarAccessTests
{
    [Theory]
    [InlineData("calendar@example.edu", true, true)]
    [InlineData("CALENDAR@example.edu", true, true)]
    [InlineData("personal@example.edu", true, true)]
    [InlineData(null, true, false)]
    [InlineData("calendar@example.edu", false, false)]
    public async Task Verification_requires_calendar_owner_and_write_access(string? owner, bool canEdit, bool valid)
    {
        using var handler = new Handler(JsonSerializer.Serialize(new { id = "calendar-id", owner = new { address = owner }, canEdit }));
        var verification = new GraphCalendarAccess(handler);
        var action = () => verification.VerifyAsync("synthetic-access-token", default);
        if (valid) await action.Should().NotThrowAsync();
        else await action.Should().ThrowAsync<GraphProbeConfigurationException>().WithMessage("*not replaced*");
        handler.Requests.Should().Be(1);
    }

    [Fact]
    public async Task Upstream_failure_does_not_expose_its_response_body()
    {
        using var handler = new Handler("private-response-details") { Status = HttpStatusCode.Forbidden };
        var action = () => new GraphCalendarAccess(handler).VerifyAsync("synthetic-access-token", default);
        var error = (await action.Should().ThrowAsync<GraphProbeConfigurationException>()).Which;
        error.Message.Should().Contain("403").And.NotContain("private-response-details");
    }

    private sealed class Handler(string body) : HttpMessageHandler, IHttpClientFactory
    {
        public HttpStatusCode Status { get; init; } = HttpStatusCode.OK;
        public int Requests { get; private set; }
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            request.Method.Should().Be(HttpMethod.Get);
            request.RequestUri!.AbsolutePath.Should().Be("/v1.0/me/calendar");
            request.Headers.Authorization!.Parameter.Should().Be("synthetic-access-token");
            return Task.FromResult(new HttpResponseMessage(Status) { Content = new StringContent(body) });
        }
    }
}
