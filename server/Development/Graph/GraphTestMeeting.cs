using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Mail;
using System.Text.Json;

namespace Server.Development.Graph;

public sealed record GraphTestMeetingResult(
    bool Created, string CalendarEmail, string CalendarId, string Subject,
    DateTimeOffset Start, DateTimeOffset End, string TimeZone, string RecipientEmail,
    string EventId, string Message);

public sealed class GraphTestMeetingException(string message) : Exception(message);

/// <summary>Creates only a test event in the verified development mailbox. Never sends separate mail.</summary>
public static class GraphTestMeeting
{
    public const string Subject = "Booking Calendar Integration Test";
    public const string GraphTimeZone = "Pacific Standard Time";

    public static bool IsEnabled(IHostEnvironment environment) =>
        environment.IsDevelopment() || environment.IsEnvironment("test");

    public static string ValidateRecipient(string? email)
    {
        var value = email?.Trim();
        if (string.IsNullOrEmpty(value) || value.Length > 254 || value.Contains('\r') || value.Contains('\n') ||
            !MailAddress.TryCreate(value, out var address) || address.Address != value ||
            !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(value))
            throw new GraphTestMeetingException("Enter a valid recipient email address without a display name.");
        return value;
    }

    public static async Task<GraphTestMeetingResult> CreateAsync(HttpClient http, string accessToken,
        GraphCalendarIdentity expectedCalendar, string recipientEmail, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var recipient = ValidateRecipient(recipientEmail);
        // Calendar metadata is verified using the same delegated token used for the write.
        using var metadataRequest = Request(HttpMethod.Get, "me/calendar?$select=id,owner,canEdit", accessToken);
        using var metadata = await http.SendAsync(metadataRequest, cancellationToken);
        EnsureSuccess(metadata);
        using var calendar = await JsonDocument.ParseAsync(await metadata.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        var root = calendar.RootElement;
        var id = String(root, "id");
        var owner = root.TryGetProperty("owner", out var ownerValue) ? String(ownerValue, "address") : null;
        if (string.IsNullOrWhiteSpace(id) || !string.Equals(id, expectedCalendar.Id, StringComparison.Ordinal) ||
            !string.Equals(owner, expectedCalendar.OwnerEmail, StringComparison.OrdinalIgnoreCase))
            throw new GraphTestMeetingException("Microsoft did not verify the saved calendar identity. Reconnect the calendar; no event was created.");
        if (!root.TryGetProperty("canEdit", out var canEdit) || canEdit.ValueKind != JsonValueKind.True)
            throw new GraphTestMeetingException("Microsoft did not confirm write access to the development calendar. Check delegated Calendars.ReadWrite consent and reconnect. No event was created.");

        // Use Pacific local time for the manually adjustable development test schedule.
        var pacific = TimeZoneInfo.FindSystemTimeZoneById("America/Los_Angeles");
        var localStart = DateTime.SpecifyKind(TimeZoneInfo.ConvertTime(now, pacific).Date.AddDays(3).AddHours(10), DateTimeKind.Unspecified);
        var start = new DateTimeOffset(localStart, pacific.GetUtcOffset(localStart));
        var end = start.AddMinutes(30);
        using var create = Request(HttpMethod.Post, $"me/calendars/{Uri.EscapeDataString(id)}/events", accessToken);
        create.Content = JsonContent.Create(new
        {
            subject = Subject,
            start = new { dateTime = localStart.ToString("s", CultureInfo.InvariantCulture), timeZone = GraphTimeZone },
            end = new { dateTime = localStart.AddMinutes(30).ToString("s", CultureInfo.InvariantCulture), timeZone = GraphTimeZone },
            attendees = new[] { new { emailAddress = new { address = recipient }, type = "required" } },
            transactionId = Guid.NewGuid().ToString(),
        });
        HttpResponseMessage response;
        try { response = await http.SendAsync(create, cancellationToken); }
        catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException)
        {
            throw new GraphTestMeetingException("The Graph create response was not received. The meeting may have been created. Check the development calendar before trying again to avoid duplicate invitations.");
        }
        using (response)
        {
            EnsureSuccess(response);
            try
            {
                using var created = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
                var eventId = String(created.RootElement, "id");
                if (response.StatusCode != HttpStatusCode.Created || string.IsNullOrWhiteSpace(eventId))
                    throw new JsonException();
                return new(true, expectedCalendar.OwnerEmail, id!, Subject, start, end, GraphTimeZone, recipient, eventId,
                    "Microsoft Graph created the event with a required attendee. Exchange handles the meeting invitation automatically; delivery to the recipient's inbox has not been confirmed.");
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException || ex is OperationCanceledException)
            {
                throw new GraphTestMeetingException("Graph accepted the request, but event details could not be read. Check the development calendar before trying again to avoid duplicate invitations.");
            }
        }
    }

    private static string? String(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;

    private static HttpRequestMessage Request(HttpMethod method, string path, string token)
    {
        var request = new HttpRequestMessage(method, $"https://graph.microsoft.com/v1.0/{path}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    private static void EnsureSuccess(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode) return;
        // Graph response bodies can contain sensitive information; never echo them.
        var guidance = response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "Microsoft rejected cached authentication. Reconnect the development calendar.",
            HttpStatusCode.Forbidden => "Microsoft denied calendar access. Check delegated Calendars.ReadWrite consent and mailbox authorization, then reconnect the development calendar.",
            HttpStatusCode.NotFound => "Microsoft could not find the development calendar. Check mailbox provisioning and reconnect the development calendar.",
            HttpStatusCode.TooManyRequests => "Microsoft Graph throttled the request. Wait before trying again.",
            _ => "Microsoft Graph could not complete the request. Check the development calendar before retrying; creation may be uncertain after a service failure.",
        };
        throw new GraphTestMeetingException($"{guidance} (HTTP {(int)response.StatusCode})");
    }
}
