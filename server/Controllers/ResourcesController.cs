using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Server.Core.Data;
using Server.Models.Resources;

namespace Server.Controllers;

public sealed class ResourcesController(AppDbContext dbContext) : ApiControllerBase
{
    [HttpGet("{id:int}")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<ActionResult<BookingResourceResponse>> GetResource(int id,
        CancellationToken cancellationToken = default)
    {
        var iamId = User.FindFirst("ucdPersonIAMID")?.Value;
        if (string.IsNullOrWhiteSpace(iamId) ||
            !await dbContext.Users.AnyAsync(user => user.IamId == iamId && user.IsActive, cancellationToken))
        {
            return Forbid();
        }

        var resource = await dbContext.Resources.AsNoTracking()
            .Where(item => item.Id == id && item.IsActive && item.Space.IsActive)
            .Select(item => new BookingResourceResponse
            {
                Id = item.Id,
                Name = item.Name,
                Category = item.Category,
                Building = item.Space.Name,
                Description = item.Description,
                Capacity = item.Capacity,
                IsReservable = item.IsReservable,
            })
            .SingleOrDefaultAsync(cancellationToken);

        return resource == null ? NotFound("That resource could not be found.") : Ok(resource);
    }
}
