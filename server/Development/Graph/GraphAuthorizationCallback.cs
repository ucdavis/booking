using System.Collections.Specialized;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Server.Development.Graph;

/// <summary>A one-use local callback. No ASP.NET request logging or application services.</summary>
public static class GraphAuthorizationCallback
{
    public static async Task<string> ReceiveCodeAsync(
        Uri redirectUri, string expectedState, Action openBrowser, CancellationToken cancellationToken)
    {
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions
        {
            Args = [],
            EnvironmentName = Environments.Development,
        });
        // This is a separate, minimal host. Never enable request/URL logging for the callback.
        builder.Logging.ClearProviders();
        builder.WebHost.UseSetting(WebHostDefaults.PreventHostingStartupKey, "true");
        builder.WebHost.UseKestrel(options => options.ListenLocalhost(redirectUri.Port));
        await using var callback = builder.Build();
        var completion = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        callback.Run(async context =>
        {
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers.Pragma = "no-cache";
            context.Response.Headers["Referrer-Policy"] = "no-referrer";
            context.Response.ContentType = "text/plain; charset=utf-8";
            if (context.Connection.RemoteIpAddress == null || !IPAddress.IsLoopback(context.Connection.RemoteIpAddress) ||
                context.Request.Host.Value != redirectUri.Authority ||
                context.Request.Path.Value != redirectUri.AbsolutePath || context.Request.Method != "GET")
            {
                context.Response.StatusCode = 404;
                return;
            }
            try
            {
                var query = new NameValueCollection();
                foreach (var pair in context.Request.Query)
                {
                    foreach (var value in pair.Value) query.Add(pair.Key, value);
                }
                var code = ValidateResponse(query, expectedState);
                await context.Response.WriteAsync("Authentication response received. You may close this tab and check the terminal for the result.", context.RequestAborted);
                await context.Response.CompleteAsync();
                completion.TrySetResult(code);
            }
            catch (GraphProbeConfigurationException ex)
            {
                context.Response.StatusCode = 400;
                await context.Response.WriteAsync("Authentication response rejected. Return to the terminal and restart the probe.", context.RequestAborted);
                await context.Response.CompleteAsync();
                completion.TrySetException(ex);
            }
            catch (Exception)
            {
                completion.TrySetException(new GraphProbeConfigurationException("Local callback failed. Restart the probe; sensitive response details are suppressed."));
            }
        });
        try
        {
            await callback.StartAsync(cancellationToken);
        }
        catch (IOException)
        {
            throw new GraphProbeConfigurationException("Cannot listen on the configured localhost callback. Check port availability; no browser was opened.");
        }
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            openBrowser();
            return await completion.Task.WaitAsync(cancellationToken);
        }
        finally
        {
            using var shutdown = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await callback.StopAsync(shutdown.Token);
        }
    }

    public static string ValidateResponse(NameValueCollection query, string expectedState)
    {
        var states = query.GetValues("state");
        if (states?.Length != 1 || string.IsNullOrEmpty(expectedState) ||
            !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(states[0] ?? ""), Encoding.UTF8.GetBytes(expectedState)))
        {
            throw new GraphProbeConfigurationException("Authentication response rejected: missing, duplicate, or mismatched state. Restart the probe.");
        }
        if (query.GetValues("error") != null)
        {
            // Extract only a bounded numeric code; never echo the response description.
            var description = query.GetValues("error_description");
            var match = description?.Length == 1
                ? Regex.Match(description[0] ?? "", @"\bAADSTS[0-9]{4,9}\b", RegexOptions.CultureInvariant)
                : Match.Empty;
            var detail = match.Success ? $" Microsoft code: {match.Value}." : "";
            var guidance = match.Value == "AADSTS50011"
                ? "Microsoft rejected the redirect URI. Compare the exact URI, including port and path, with the Web redirect URI on this application registration."
                : "Microsoft sign-in returned an error or consent was denied. Check the Microsoft sign-in logs for details.";
            throw new GraphProbeConfigurationException(guidance + detail);
        }
        var codes = query.GetValues("code");
        if (codes?.Length != 1 || string.IsNullOrWhiteSpace(codes[0]))
        {
            throw new GraphProbeConfigurationException("Authentication response rejected: a single authorization code was required. Restart the probe.");
        }
        return codes[0]!;
    }
}
