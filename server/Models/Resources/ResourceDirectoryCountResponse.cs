namespace Server.Models.Resources;

public sealed class ResourceDirectoryCountResponse
{
    public List<ResourceTypeCountResponse> Types { get; init; } = [];
    public List<ResourceLocationCountResponse> Locations { get; init; } = [];
}

public sealed class ResourceTypeCountResponse
{
    public string Category { get; init; } = string.Empty;
    public int Count { get; init; }
}

public sealed class ResourceLocationCountResponse
{
    public int SpaceId { get; init; }
    public string Name { get; init; } = string.Empty;
    public int Count { get; init; }
}
