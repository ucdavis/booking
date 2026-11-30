using System.Collections.Specialized;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Server.Development.Graph;
using Server.Helpers;
using Server.Services;

namespace Server.Controllers;

[Route("api/development-graph")]
[Authorize(Policy = AuthenticationHelper.SiteAdminPolicy)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class DevelopmentGraphController(
    IHostEnvironment environment, IDevelopmentGraphConnection connection,
    GraphConnectionAttempts attempts, IAuthorizationService authorization) : ApiControllerBase
{
    private const string CorrelationCookie = "Booking.Graph.Correlation";

    private IActionResult? Guard()
    {
        if (User.Identity?.IsAuthenticated != true || EmulationService.IsEmulating(HttpContext) || Session() == null)
            return StatusCode(StatusCodes.Status403Forbidden);
        return null;
    }

    private string? Session()
    {
        var session = HttpContext.Items[EmulationService.SessionItemKey] as string;
        var iam = User.FindFirst("ucdPersonIAMID")?.Value;
        return string.IsNullOrWhiteSpace(session) || string.IsNullOrWhiteSpace(iam) ? null : $"{iam}:{session}";
    }

    [HttpGet("status")]
    public async Task<IActionResult> Status(CancellationToken cancellationToken)
    {
        var denied = Guard();
        if (denied != null) return denied;
        try { return Ok((await connection.StatusAsync(cancellationToken)) with { LastError = attempts.TakeError(Session()!) }); }
        catch (Exception ex)
        {
            var configurationError = ex as GraphProbeConfigurationException;
            return Ok(new GraphConnectionStatus(configurationError?.ReconnectAllowed == true, false, null, null,
                DevelopmentGraphConnection.SafeError(ex), TestMeetingEnabled: GraphTestMeeting.IsEnabled(environment)));
        }
    }

    [HttpPost("connect")]
    public async Task<IActionResult> Connect(CancellationToken cancellationToken)
    {
        var denied = Guard();
        if (denied != null) return denied;
        try
        {
            var state = GraphConnectionAttempts.RandomValue();
            var start = await connection.BeginAsync(state, cancellationToken);
            // Discard an older attempt from this browser before installing its replacement.
            attempts.Take(Request.Cookies[CorrelationCookie], Session()!);
            var correlation = GraphConnectionAttempts.RandomValue();
            attempts.Add(correlation, state, start.Verifier, Session()!);
            Response.Cookies.Append(CorrelationCookie, correlation, new CookieOptions
            {
                HttpOnly = true, Secure = !environment.IsDevelopment() || Request.IsHttps, SameSite = SameSiteMode.Lax,
                Path = DevelopmentGraphConnection.CallbackPath, MaxAge = TimeSpan.FromMinutes(10), IsEssential = true,
            });
            return Ok(new { authorizationUrl = start.Url.AbsoluteUri });
        }
        catch (Exception ex) { return BadRequest($"Could not start Microsoft sign-in. {DevelopmentGraphConnection.SafeError(ex)}"); }
    }

    // Never challenge Booking login from a callback: that could copy the code into returnUrl.
    // Authorize explicitly instead, with the original Booking session and correlation cookie.
    [AllowAnonymous]
    [HttpGet("callback")]
    public async Task<IActionResult> Callback(CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        var denied = Guard();
        if (denied != null) return denied;
        if (!(await authorization.AuthorizeAsync(User, HttpContext, AuthenticationHelper.SiteAdminPolicy)).Succeeded)
            return StatusCode(StatusCodes.Status403Forbidden);
        var attempt = attempts.Take(Request.Cookies[CorrelationCookie], Session()!);
        Response.Cookies.Delete(CorrelationCookie, new CookieOptions { Path = DevelopmentGraphConnection.CallbackPath });
        if (attempt == null)
        {
            attempts.SetError(Session()!, "The sign-in attempt expired or did not match this browser session. Start the connection again.");
            return Redirect("/admin?graphConnection=failed");
        }
        try
        {
            var query = new NameValueCollection();
            foreach (var pair in Request.Query)
                foreach (var value in pair.Value) query.Add(pair.Key, value);
            await connection.CompleteAsync(query, attempt.State, attempt.Verifier, cancellationToken);
            return Redirect("/admin?graphConnection=connected");
        }
        catch (Exception ex)
        {
            attempts.SetError(Session()!, $"Microsoft sign-in could not be completed. {DevelopmentGraphConnection.SafeError(ex)}");
            return Redirect("/admin?graphConnection=failed");
        }
    }

    public sealed record TestMeetingRequest(string RecipientEmail);

    [HttpPost("test-meeting")]
    public async Task<IActionResult> CreateTestMeeting([FromBody] TestMeetingRequest request, CancellationToken cancellationToken)
    {
        if (!GraphTestMeeting.IsEnabled(environment)) return NotFound();
        var denied = Guard();
        if (denied != null) return denied;
        try
        {
            var recipient = GraphTestMeeting.ValidateRecipient(request.RecipientEmail);
            return Ok(await connection.CreateTestMeetingAsync(recipient, cancellationToken));
        }
        catch (Exception ex) { return BadRequest(DevelopmentGraphConnection.SafeError(ex)); }
    }

    [HttpPost("check")]
    public async Task<IActionResult> Check(CancellationToken cancellationToken)
    {
        var denied = Guard();
        if (denied != null) return denied;
        try { return Ok(await connection.CheckAsync(cancellationToken)); }
        catch (Exception ex) { return Ok(new GraphConnectionCheck(false, DevelopmentGraphConnection.SafeError(ex))); }
    }
}
