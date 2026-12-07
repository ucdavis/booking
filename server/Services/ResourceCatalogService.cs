using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Server.Core.Data;
using Server.Core.Domain;
using Server.Core.Resources;
using Server.Models.Catalog;

namespace Server.Services;

public sealed class ResourceCatalogService(AppDbContext db)
{
    public async Task<CatalogResponse> GetCatalog(CancellationToken ct)
    {
        var resources = await db.Resources.AsNoTracking().Include(resource => resource.Space)
            .Where(resource => resource.IsActive && resource.Space.IsActive).OrderBy(resource => resource.Name).ToListAsync(ct);
        var published = await db.ResourceConfigs.AsNoTracking()
            .Where(config => config.PublishedAt != null && config.Resource.IsActive && config.Resource.Space.IsActive &&
                !db.ResourceConfigs.Any(newer => newer.ResourceId == config.ResourceId &&
                    newer.PublishedAt != null && newer.Version > config.Version))
            .Select(config => new { config.ResourceId, config.DetailsSchemaVersion, config.DetailsJson })
            .ToDictionaryAsync(config => config.ResourceId, ct);
        var byId = resources.ToDictionary(resource => resource.Id);

        string? PublicAccess(Resource resource)
        {
            var visited = new HashSet<int>();
            while (visited.Add(resource.Id))
            {
                if (!published.ContainsKey(resource.Id)) return null;
                if (resource.ParentResourceId == null)
                    return resource.PublicAccess == "availability" || resource.PublicAccess == "details" ? resource.PublicAccess : null;
                if (!byId.TryGetValue(resource.ParentResourceId.Value, out var parent)) return null;
                resource = parent;
            }
            return null;
        }

        var access = resources.ToDictionary(resource => resource.Id, PublicAccess);
        var visible = resources.Where(resource => access[resource.Id] != null).ToList();
        var responses = visible.Select(resource =>
        {
            var config = published[resource.Id];
            var showDetails = access[resource.Id] == "details";
            var metadata = showDetails ? ResourceDisplayMetadata.Read(config.DetailsSchemaVersion, config.DetailsJson) : new();
            var children = visible.Count(child => child.ParentResourceId == resource.Id);
            return new CatalogResourceResponse
            {
                Id = resource.Id, Name = resource.Name, Kind = resource.Category.ToLowerInvariant(),
                Building = resource.Space.Name, BuildingCode = resource.Space.Slug, TimeZoneId = resource.Space.TimeZoneId,
                Description = showDetails ? resource.Description : null, Capacity = showDetails ? resource.Capacity : null,
                IsReservable = resource.IsReservable,
                ParentResourceId = resource.ParentResourceId,
                ParentName = resource.ParentResourceId == null ? null : byId[resource.ParentResourceId.Value].Name,
                ChildResourceCount = children, ReservationMode = !resource.IsReservable ? "child-resources" : "whole-resource",
                RequiresApproval = resource.ApprovalMode == "manual", Floor = metadata.Floor, Features = metadata.Features,
                OpeningHours = ReadOpeningHours(config.DetailsSchemaVersion, config.DetailsJson),
            };
        }).ToList();
        return new CatalogResponse
        {
            Resources = responses,
            Buildings = visible.GroupBy(resource => resource.SpaceId).Select(group => new CatalogBuildingResponse
            {
                Id = group.Key, Code = group.First().Space.Slug, Name = group.First().Space.Name,
                Address = group.Any(resource => access[resource.Id] == "details") ? group.First().Space.Address : null,
                ResourceCount = group.Count(),
            }).OrderBy(building => building.Name).ToList(),
        };
    }

    private static Dictionary<string, List<CatalogOpeningInterval>>? ReadOpeningHours(int schemaVersion, string detailsJson)
    {
        if (schemaVersion != 1) return null;
        try
        {
            using var document = JsonDocument.Parse(detailsJson);
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty("openingHours", out var hours) || hours.ValueKind != JsonValueKind.Object) return null;
            var result = new Dictionary<string, List<CatalogOpeningInterval>>();
            foreach (var day in new[] { "monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday" })
            {
                if (!hours.TryGetProperty(day, out var intervals)) continue;
                if (intervals.ValueKind != JsonValueKind.Array) return null;
                var safeIntervals = new List<CatalogOpeningInterval>();
                foreach (var interval in intervals.EnumerateArray())
                {
                    if (interval.ValueKind != JsonValueKind.Object || !interval.TryGetProperty("start", out var start) ||
                        !interval.TryGetProperty("end", out var end) || start.ValueKind != JsonValueKind.String || end.ValueKind != JsonValueKind.String ||
                        !TimeOnly.TryParseExact(start.GetString(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var startTime) ||
                        !TimeOnly.TryParseExact(end.GetString(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var endTime) || startTime >= endTime) return null;
                    safeIntervals.Add(new(start.GetString()!, end.GetString()!));
                }
                result[day] = safeIntervals;
            }
            return result;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
