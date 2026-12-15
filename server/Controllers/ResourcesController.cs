using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Server.Core.Data;
using Server.Models.Resources;

namespace Server.Controllers;

public sealed class ResourcesController(
    AppDbContext dbContext,
    ILogger<ResourcesController> logger,
    IHostEnvironment environment) : ApiControllerBase
{
    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<ActionResult<List<ResourceDirectoryResponse>>> GetResources(
        CancellationToken cancellationToken = default)
    {
        return Ok(await LoadVisibleResources(true, cancellationToken));
    }

    //revisit query strcuture if requests are slow. Could be a lot of data to load and filter in memory.
    [HttpGet("count")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<ActionResult<ResourceDirectoryCountResponse>> GetCount(
        CancellationToken cancellationToken = default)
    {
        var timing = environment.IsDevelopment() && logger.IsEnabled(LogLevel.Information)
            ? new ResourceCountTiming()
            : null;
        var resources = await LoadVisibleResources(false, cancellationToken, timing);
        var groupingStarted = timing == null ? 0 : Stopwatch.GetTimestamp();
        var response = new ResourceDirectoryCountResponse
        {
            Types = resources.GroupBy(resource => resource.Category.Trim().ToLowerInvariant())
                .OrderBy(group => group.Key, StringComparer.Ordinal)
                .Select(group => new ResourceTypeCountResponse { Category = group.Key, Count = group.Count() })
                .ToList(),
            Locations = resources.GroupBy(resource => resource.SpaceId)
                .Select(group => new ResourceLocationCountResponse
                {
                    SpaceId = group.Key,
                    Name = group.First().Building,
                    Count = group.Count(),
                })
                .OrderBy(location => location.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(location => location.SpaceId).ToList(),
        };
        if (timing != null)
        {
            var groupingMs = Stopwatch.GetElapsedTime(groupingStarted).TotalMilliseconds;
            var processingMs = Stopwatch.GetElapsedTime(timing.StartedAt).TotalMilliseconds;
            logger.LogInformation(
                "Resource count timings: loaded {LoadedRowCount} rows, visible {VisibleRowCount} rows; " +
                "database load {DatabaseLoadMs:F3} ms, visibility {VisibilityMs:F3} ms, " +
                "grouping {GroupingMs:F3} ms, total processing {ProcessingMs:F3} ms",
                timing.LoadedRowCount, resources.Count, timing.DatabaseLoadMs, timing.VisibilityMs,
                groupingMs, processingMs);
        }
        return Ok(response);
    }

    private sealed class ResourceCountTiming
    {
        public long StartedAt { get; } = Stopwatch.GetTimestamp();
        public int LoadedRowCount { get; set; }
        public double DatabaseLoadMs { get; set; }
        public double VisibilityMs { get; set; }
    }

    // Both endpoints resolve the same hierarchy and permissions. The count endpoint omits display details.
    private async Task<List<ResourceDirectoryResponse>> LoadVisibleResources(bool includeDetails,
        CancellationToken cancellationToken, ResourceCountTiming? timing = null)
    {
        var iamId = User.FindFirst("ucdPersonIAMID")?.Value;

        var query = dbContext.Resources.AsNoTracking();
        if (timing != null)
        {
            query = query.TagWith("Resources.Count");
        }
        var databaseStarted = timing == null ? 0 : Stopwatch.GetTimestamp();
        var rows = await query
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
                    Name = includeDetails ? resource.Name : string.Empty,
                    Category = resource.Category,
                    SpaceId = resource.SpaceId,
                    Building = resource.Space.Name,
                    ParentName = !includeDetails || resource.ParentResource == null ? null : resource.ParentResource.Name,
                    Description = includeDetails ? resource.Description : null,
                    Capacity = includeDetails ? resource.Capacity : null,
                    IsReservable = resource.IsReservable,
                    RequiresApproval = resource.ApprovalMode == "manual",
                },
            })
            .ToListAsync(cancellationToken);

        var visibilityStarted = timing == null ? 0 : Stopwatch.GetTimestamp();
        if (timing != null)
        {
            timing.DatabaseLoadMs = Stopwatch.GetElapsedTime(databaseStarted, visibilityStarted).TotalMilliseconds;
            timing.LoadedRowCount = rows.Count;
        }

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

        if (timing != null)
        {
            timing.VisibilityMs = Stopwatch.GetElapsedTime(visibilityStarted).TotalMilliseconds;
        }
        return resources;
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
