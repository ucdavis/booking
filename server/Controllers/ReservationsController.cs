using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Server.Core.Data;
using Server.Models.Catalog;
using Server.Services;

namespace Server.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ReservationsController(AppDbContext db, ResourceCatalogService catalog) : ApiControllerBase
{
    [HttpGet("mine")]
    public async Task<ActionResult<List<MyReservationResponse>>> Mine(CancellationToken cancellationToken = default)
    {
        var iamId = User.FindFirst("ucdPersonIAMID")?.Value;
        if (User.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(iamId)) return Unauthorized();
        var userId = await db.Users.AsNoTracking().Where(user => user.IamId == iamId && user.IsActive)
            .Select(user => (int?)user.Id).SingleOrDefaultAsync(cancellationToken);
        if (userId == null) return Forbid();
        var reservations = await db.Reservations.AsNoTracking()
            .Where(reservation => reservation.ReservationSeries.RequesterUserId == userId.Value)
            .OrderBy(reservation => reservation.StartsAt).ThenBy(reservation => reservation.Id)
            .Select(reservation => new MyReservationResponse
            {
                Id = reservation.Id, ResourceId = reservation.ReservationSeries.ResourceId,
                ResourceName = reservation.ReservationSeries.Resource.Name, ResourceKind = reservation.ReservationSeries.Resource.Category.ToLower(),
                Building = reservation.ReservationSeries.Resource.Space.Name, TimeZoneId = reservation.ReservationSeries.TimeZoneId,
                Purpose = reservation.ReservationSeries.Title, Start = reservation.StartsAt, End = reservation.EndsAt, Status = reservation.Status,
            }).ToListAsync(cancellationToken);
        if (reservations.Count > 0)
        {
            var visibleIds = (await catalog.GetCatalog(cancellationToken)).Resources.Select(resource => resource.Id).ToHashSet();
            foreach (var reservation in reservations) reservation.CanViewResource = visibleIds.Contains(reservation.ResourceId);
        }
        return Ok(reservations);
    }
}
