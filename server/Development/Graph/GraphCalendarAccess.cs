using System.Net.Http.Headers;
using System.Net.Mail;
using System.Text.Json;

namespace Server.Development.Graph;

public sealed record GraphCalendarIdentity(string Id, string OwnerEmail)
{
    public static bool IsValidOwner(string? email) => !string.IsNullOrWhiteSpace(email) && email.Length <= 254 &&
        !email.Contains('\r') && !email.Contains('\n') && MailAddress.TryCreate(email, out var address) &&
        string.Equals(email, address.Address, StringComparison.OrdinalIgnoreCase);
}

public interface IGraphCalendarAccess
{
    Task<GraphCalendarIdentity> VerifyAsync(string accessToken, CancellationToken cancellationToken);
}

/// <summary>Discover the signed-in account's own default calendar using read-only metadata.</summary>
public sealed class GraphCalendarAccess(IHttpClientFactory clients) : IGraphCalendarAccess
{
    public async Task<GraphCalendarIdentity> VerifyAsync(string accessToken, CancellationToken cancellationToken)
    {
        using var http = clients.CreateClient("GraphCalendar");
        return await VerifyAsync(http, accessToken, cancellationToken);
    }

    public static async Task<GraphCalendarIdentity> VerifyAsync(HttpClient http, string accessToken, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://graph.microsoft.com/v1.0/me/calendar?$select=id,owner,canEdit");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new GraphProbeConfigurationException($"Microsoft could not verify calendar access (HTTP {(int)response.StatusCode}). The active connection was not replaced.");
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(id.GetString()) ||
            !root.TryGetProperty("owner", out var owner) || owner.ValueKind != JsonValueKind.Object ||
            !owner.TryGetProperty("address", out var address) || address.ValueKind != JsonValueKind.String ||
            !GraphCalendarIdentity.IsValidOwner(address.GetString()) ||
            !root.TryGetProperty("canEdit", out var canEdit) || canEdit.ValueKind != JsonValueKind.True)
            throw new GraphProbeConfigurationException("Microsoft did not return a valid default-calendar identity with write access. The active connection was not replaced.");
        return new(id.GetString()!, address.GetString()!);
    }
}
