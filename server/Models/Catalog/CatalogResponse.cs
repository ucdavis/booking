namespace Server.Models.Catalog;

public sealed class CatalogResponse
{
    public List<CatalogBuildingResponse> Buildings { get; init; } = [];
    public List<CatalogResourceResponse> Resources { get; init; } = [];
}

public sealed class CatalogBuildingResponse
{
    public int Id { get; init; }
    public required string Code { get; init; }
    public required string Name { get; init; }
    public string? Address { get; init; }
    public int ResourceCount { get; init; }
}

public sealed class CatalogResourceResponse
{
    public int Id { get; init; }
    public required string Name { get; init; }
    public required string Kind { get; init; }
    public required string Building { get; init; }
    public required string BuildingCode { get; init; }
    public required string TimeZoneId { get; init; }
    public string? Description { get; init; }
    public int? Capacity { get; init; }
    public int? ParentResourceId { get; init; }
    public string? ParentName { get; init; }
    public int ChildResourceCount { get; init; }
    public bool IsReservable { get; init; }
    public required string ReservationMode { get; init; }
    public bool RequiresApproval { get; init; }
    public string? Floor { get; init; }
    public string[] Features { get; init; } = [];
    public Dictionary<string, List<CatalogOpeningInterval>>? OpeningHours { get; init; }
}

public sealed record CatalogOpeningInterval(string Start, string End);

public sealed class MyReservationResponse
{
    public int Id { get; init; }
    public int ResourceId { get; init; }
    public required string ResourceName { get; init; }
    public required string ResourceKind { get; init; }
    public required string Building { get; init; }
    public required string TimeZoneId { get; init; }
    public string? Purpose { get; init; }
    public DateTimeOffset Start { get; init; }
    public DateTimeOffset End { get; init; }
    public required string Status { get; init; }
    public bool CanViewResource { get; set; }
}
