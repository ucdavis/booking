namespace Server.Models.Resources;

public sealed class BookingResourceResponse
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Category { get; init; } = string.Empty;
    public string Building { get; init; } = string.Empty;
    public string? Description { get; init; }
    public int? Capacity { get; init; }
    public bool IsReservable { get; init; }
    public List<ResourceDirectoryResponse> Children { get; init; } = [];
}
