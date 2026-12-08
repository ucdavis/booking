using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Server.Core.Data;
using Server.Models.Reservations;

namespace Server.Controllers;

public sealed class ReservationsController(AppDbContext dbContext) : ApiControllerBase
{
    [HttpGet("upcoming")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<ActionResult<List<UpcomingReservationResponse>>> GetUpcoming(
        CancellationToken cancellationToken = default)
    {
        var iamId = User.FindFirst("ucdPersonIAMID")?.Value;
        if (string.IsNullOrWhiteSpace(iamId))
        {
            return Forbid();
        }

        var now = DateTimeOffset.UtcNow;
        var reservations = await dbContext.Reservations.AsNoTracking()
            .Where(reservation =>
                reservation.ReservationSeries.RequesterUser.IamId == iamId &&
                reservation.ReservationSeries.RequesterUser.IsActive &&
                reservation.StartsAt >= now &&
                (reservation.Status == "pending" || reservation.Status == "approved"))
            .OrderBy(reservation => reservation.StartsAt)
            .ThenBy(reservation => reservation.Id)
            .Select(reservation => new UpcomingReservationResponse
            {
                Id = reservation.Id,
                ResourceId = reservation.ReservationSeries.ResourceId,
                ResourceName = reservation.ReservationSeries.Resource.Name,
                ResourceKind = reservation.ReservationSeries.Resource.Category,
                Building = reservation.ReservationSeries.Resource.Space.Name,
                Purpose = reservation.ReservationSeries.Title,
                Start = reservation.StartsAt,
                End = reservation.EndsAt,
                Status = reservation.Status,
            })
            .ToListAsync(cancellationToken);

        return Ok(reservations);
    }
}
