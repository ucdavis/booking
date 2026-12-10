using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Server.Core.Data;
using Server.Models.Resources;

namespace Server.Controllers;

public sealed class ResourcesController(AppDbContext dbContext) : ApiControllerBase
{
    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<ActionResult<List<ResourceDirectoryResponse>>> GetResources(
        CancellationToken cancellationToken = default)
    {
        var iamId = User.FindFirst("ucdPersonIAMID")?.Value;

        var rows = await dbContext.Resources.AsNoTracking()
            .Where(resource => resource.IsActive && resource.Space.IsActive)
            .OrderBy(resource => resource.Space.Name).ThenBy(resource => resource.Name).ThenBy(resource => resource.Id)
            .Select(resource => new
            {
                resource.ParentResourceId,
                resource.PublicAccess,
                HasManagementAccess = dbContext.Users.Any(user => user.IamId == iamId && user.IsActive &&
                    (user.IsAdmin || dbContext.TeamPermissions.Any(permission => permission.TeamId == resource.TeamId &&
                        permission.UserId == user.Id))),
                HasReservableChildren = dbContext.Resources.Any(child =>
                    child.ParentResourceId == resource.Id && child.IsActive && child.IsReservable),
                Summary = new ResourceDirectoryResponse
                {
                    Id = resource.Id,
                    Name = resource.Name,
                    Category = resource.Category,
                    SpaceId = resource.SpaceId,
                    Building = resource.Space.Name,
                    ParentName = resource.ParentResource == null ? null : resource.ParentResource.Name,
                    Description = resource.Description,
                    Capacity = resource.Capacity,
                    IsReservable = resource.IsReservable,
                    RequiresApproval = resource.ApprovalMode == "manual",
                },
            })
            .ToListAsync(cancellationToken);

        // Resolve inherited visibility from the narrow projection without querying each ancestor.
        // Starting at visible roots also excludes orphaned, cyclic, and inactive branches.
        var children = rows.ToLookup(row => row.ParentResourceId);
        var pending = new Queue<int>(rows.Where(row => row.ParentResourceId == null &&
                (row.PublicAccess == "availability" || row.PublicAccess == "details" ||
                    row.HasManagementAccess))
            .Select(row => row.Summary.Id));
        var visibleIds = new HashSet<int>();
        while (pending.TryDequeue(out var id))
        {
            if (!visibleIds.Add(id))
            {
                continue;
            }
            foreach (var child in children[id])
            {
                pending.Enqueue(child.Summary.Id);
            }
        }

        var resources = rows.Where(row => visibleIds.Contains(row.Summary.Id) &&
                (row.Summary.IsReservable || row.HasReservableChildren))
            .Select(row => row.Summary).ToList();

        return Ok(resources);
    }

    [HttpGet("{id:int}")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<ActionResult<BookingResourceResponse>> GetResource(int id,
        CancellationToken cancellationToken = default)
    {
        var iamId = User.FindFirst("ucdPersonIAMID")?.Value;
        if (string.IsNullOrWhiteSpace(iamId))
        {
            return Forbid();
        }
        if (!await CanViewResource(id, iamId, cancellationToken))
        {
            return NotFound("That resource could not be found.");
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
                Children = dbContext.Resources
                    .Where(child => child.ParentResourceId == item.Id && child.IsActive &&
                        child.IsReservable && child.Space.IsActive)
                    .OrderBy(child => child.Name).ThenBy(child => child.Id)
                    .Select(child => new ResourceDirectoryResponse
                    {
                        Id = child.Id,
                        Name = child.Name,
                        Category = child.Category,
                        SpaceId = child.SpaceId,
                        Building = child.Space.Name,
                        ParentName = item.Name,
                        Description = child.Description,
                        Capacity = child.Capacity,
                        IsReservable = child.IsReservable,
                        RequiresApproval = child.ApprovalMode == "manual",
                    }).ToList(),
            })
            .SingleOrDefaultAsync(cancellationToken);

        return resource == null ? NotFound("That resource could not be found.") : Ok(resource);
    }

    private async Task<bool> CanViewResource(int id, string iamId,
        CancellationToken cancellationToken)
    {
        var current = await dbContext.Resources.AsNoTracking()
            .Where(resource => resource.Id == id && resource.IsActive && resource.Space.IsActive)
            .Select(resource => new
            {
                resource.Id,
                resource.TeamId,
                resource.SpaceId,
                resource.ParentResourceId,
                resource.PublicAccess,
                HasManagementAccess = dbContext.Users.Any(user => user.IamId == iamId && user.IsActive &&
                    (user.IsAdmin || dbContext.TeamPermissions.Any(permission => permission.TeamId == resource.TeamId &&
                        permission.UserId == user.Id))),
            }).SingleOrDefaultAsync(cancellationToken);
        if (current == null)
        {
            return false;
        }

        // Visibility belongs to the root. Resolve only this resource's ancestors;
        // malformed or inactive branches remain inaccessible even to administrators.
        var hasManagementAccess = current.HasManagementAccess;
        var teamId = current.TeamId;
        var spaceId = current.SpaceId;
        var visited = new HashSet<int> { current.Id };
        while (current.ParentResourceId != null)
        {
            var parentId = current.ParentResourceId.Value;
            if (!visited.Add(parentId))
            {
                return false;
            }
            current = await dbContext.Resources.AsNoTracking()
                .Where(resource => resource.Id == parentId && resource.TeamId == teamId &&
                    resource.SpaceId == spaceId && resource.IsActive && resource.Space.IsActive)
                .Select(resource => new
                {
                    resource.Id,
                    resource.TeamId,
                    resource.SpaceId,
                    resource.ParentResourceId,
                    resource.PublicAccess,
                    HasManagementAccess = hasManagementAccess,
                }).SingleOrDefaultAsync(cancellationToken);
            if (current == null)
            {
                return false;
            }
        }

        return current.PublicAccess == "availability" || current.PublicAccess == "details" || hasManagementAccess;
    }
}
