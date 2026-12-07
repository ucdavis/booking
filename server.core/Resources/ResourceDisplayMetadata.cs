using System.Text.Json;

namespace Server.Core.Resources;

// Public display fields within versioned ResourceConfig.DetailsJson. Never publish that whole document.
public sealed class ResourceDisplayMetadata
{
    public string? Floor { get; init; }
    public string[] Features { get; init; } = [];

    public static string? Validate(JsonElement root)
    {
        if (!root.TryGetProperty("catalog", out var catalog)) return null;
        if (catalog.ValueKind != JsonValueKind.Object) return "Resource catalog metadata must be an object.";
        if (catalog.TryGetProperty("floor", out var floor) &&
            (floor.ValueKind != JsonValueKind.String || floor.GetString()!.Length > 200))
            return "Resource floor must be text of no more than 200 characters.";
        if (catalog.TryGetProperty("features", out var features))
        {
            if (features.ValueKind != JsonValueKind.Array || features.GetArrayLength() > 30)
                return "Resource features must be an array of no more than 30 labels.";
            foreach (var feature in features.EnumerateArray())
            {
                if (feature.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(feature.GetString()) || feature.GetString()!.Length > 100)
                    return "Resource features need nonempty labels of no more than 100 characters.";
            }
        }
        return null;
    }

    public static ResourceDisplayMetadata Read(int version, string json)
    {
        if (version != 1) return new();
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || Validate(root) != null || !root.TryGetProperty("catalog", out var catalog)) return new();
            return new()
            {
                Floor = catalog.TryGetProperty("floor", out var floor) ? floor.GetString() : null,
                Features = catalog.TryGetProperty("features", out var features)
                    ? features.EnumerateArray().Select(feature => feature.GetString()!).ToArray() : [],
            };
        }
        catch (JsonException)
        {
            return new();
        }
    }
}
