using System.Collections.Specialized;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Server.Development.Graph;

/// <summary>Validates the Microsoft authorization response for the calendar connection.</summary>
public static class GraphAuthorizationCallback
{
    public static string ValidateResponse(NameValueCollection query, string expectedState)
    {
        var states = query.GetValues("state");
        if (states?.Length != 1 || string.IsNullOrEmpty(expectedState) ||
            !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(states[0] ?? ""), Encoding.UTF8.GetBytes(expectedState)))
        {
            throw new GraphProbeConfigurationException("Authentication response rejected: missing, duplicate, or mismatched state. Start the calendar connection again.");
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
            throw new GraphProbeConfigurationException("Authentication response rejected: a single authorization code was required. Start the calendar connection again.");
        }
        return codes[0]!;
    }
}
