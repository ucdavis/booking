namespace Server.Models.Resources;

public sealed class ResourceDirectoryResponse
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Category { get; init; } = string.Empty;
    public int SpaceId { get; init; }
    public string Building { get; init; } = string.Empty;
    public string? ParentName { get; init; }
    public string? Description { get; init; }
    public int? Capacity { get; init; }
    public bool IsReservable { get; init; }
    public bool RequiresApproval { get; init; }
}
