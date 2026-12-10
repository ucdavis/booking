namespace Server.Models.Reservations;

public sealed class UpcomingReservationResponse
{
    public int Id { get; init; }
    public int ResourceId { get; init; }
    public string ResourceName { get; init; } = string.Empty;
    public string ResourceKind { get; init; } = string.Empty;
    public string Building { get; init; } = string.Empty;
    public string? Purpose { get; init; }
    public DateTimeOffset Start { get; init; }
    public DateTimeOffset End { get; init; }
    public string Status { get; init; } = string.Empty;
}
