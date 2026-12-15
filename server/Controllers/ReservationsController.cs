using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Server.Core.Data;
using Server.Core.Domain;
using Server.Models.Reservations;
using Server.Services;

namespace Server.Controllers;

public sealed class ReservationsController(AppDbContext dbContext) : ApiControllerBase
{
    [HttpPost("{id:int}/cancel")]
    public async Task<IActionResult> Cancel(int id, CancellationToken cancellationToken = default)
    {
        var iamId = User.FindFirst("ucdPersonIAMID")?.Value;
        if (string.IsNullOrWhiteSpace(iamId))
        {
            return Forbid();
        }

        var reservation = await dbContext.Reservations.SingleOrDefaultAsync(item =>
            item.Id == id && item.ReservationSeries.RequesterUser.IamId == iamId &&
            item.ReservationSeries.RequesterUser.IsActive, cancellationToken);
        if (reservation == null)
        {
            return NotFound("That reservation could not be found.");
        }

        // A repeated request after a successful cancellation must not append another event.
        if (reservation.Status == "canceled")
        {
            return NoContent();
        }

        var now = DateTimeOffset.UtcNow;
        if (reservation.StartsAt < now ||
            (reservation.Status != "pending" && reservation.Status != "approved"))
        {
            return Conflict("Only upcoming pending or confirmed reservations can be canceled.");
        }

        // Check ownership as the effective user, but preserve the real actor in the audit trail.
        var actorIamId = EmulationService.GetActor(HttpContext).FindFirst("ucdPersonIAMID")?.Value;
        var actor = await dbContext.Users.AsNoTracking()
            .Where(user => user.IamId == actorIamId && user.IsActive)
            .Select(user => new { user.Id, user.Name })
            .SingleOrDefaultAsync(cancellationToken);
        if (actor == null)
        {
            return Forbid();
        }

        var previousStatus = reservation.Status;
        reservation.Status = "canceled";
        reservation.Revision++;
        reservation.UpdatedAt = now;
        dbContext.ReservationEvents.Add(new ReservationEvent
        {
            Reservation = reservation,
            ReservationRevision = reservation.Revision,
            EventType = "canceled",
            ActorUserId = actor.Id,
            ActorName = actor.Name,
            OccurredAt = now,
            DetailsJson = JsonSerializer.Serialize(new { previousStatus, status = "canceled", requesterIamId = iamId }),
        });

        try
        {
            // One SaveChanges transaction commits the status and audit event together.
            // Revision is a concurrency token, so a concurrent change rolls back both writes.
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict("This reservation changed while canceling. Refresh your reservations and try again.");
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException sqlException &&
            (sqlException.Number == 2601 || sqlException.Number == 2627))
        {
            // Concurrent requests may encounter the unique event revision before the update conflict.
            return Conflict("This reservation changed while canceling. Refresh your reservations and try again.");
        }

        return NoContent();
    }

    [HttpGet("upcoming")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<ActionResult<List<UpcomingReservationResponse>>> GetUpcoming(
        CancellationToken cancellationToken = default, [FromQuery] int? limit = null)
    {
        var iamId = User.FindFirst("ucdPersonIAMID")?.Value;
        if (string.IsNullOrWhiteSpace(iamId))
        {
            return Forbid();
        }

        if (limit.HasValue && limit.Value <= 0)
        {
            return BadRequest("The limit must be a positive integer.");
        }

        var now = DateTimeOffset.UtcNow;
        var query = dbContext.Reservations.AsNoTracking()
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
            });
        if (limit.HasValue)
        {
            query = query.Take(limit.Value);
        }
        var reservations = await query.ToListAsync(cancellationToken);

        return Ok(reservations);
    }
}
